using System.Globalization;
using System.Text;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WhatsAppEnterpriseBot.Data;
using WhatsAppEnterpriseBot.Dtos.Bulk;
using WhatsAppEnterpriseBot.Models;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// Sequential Excel stream importer with batched tenant-scoped upserts (PRD Use Case 3).
/// </summary>
public sealed class BulkProductProcessor : IBulkProductProcessor
{
    private const int BatchSize = 100;

    private readonly AppDbContext _db;
    private readonly ILogger<BulkProductProcessor> _logger;

    static BulkProductProcessor()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public BulkProductProcessor(AppDbContext db, ILogger<BulkProductProcessor> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<BulkImportResultDto> ProcessExcelStreamAsync(Stream fileStream, int tenantId)
    {
        if (tenantId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tenantId), "tenantId must be a positive integer.");
        }

        ArgumentNullException.ThrowIfNull(fileStream);

        var processedCount = 0;
        var successCount = 0;
        var failedRowsLog = new List<string>();
        var batch = new List<ParsedProductRow>(BatchSize);
        var headerSkipped = false;
        var rowNumber = 0;

        using var reader = ExcelReaderFactory.CreateReader(fileStream);

        while (reader.Read())
        {
            rowNumber++;

            if (!headerSkipped && IsHeaderRow(reader))
            {
                headerSkipped = true;
                continue;
            }

            processedCount++;

            try
            {
                batch.Add(ParseRow(reader, rowNumber));
            }
            catch (Exception ex)
            {
                failedRowsLog.Add($"Row {rowNumber}: {ex.Message}");
                _logger.LogWarning(ex, "Skipping corrupted row {RowNumber} for tenant {TenantId}.", rowNumber, tenantId);
                continue;
            }

            if (batch.Count >= BatchSize)
            {
                var batchResult = await UpsertBatchAsync(batch, tenantId);
                successCount += batchResult.SuccessCount;
                failedRowsLog.AddRange(batchResult.Failures);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            var batchResult = await UpsertBatchAsync(batch, tenantId);
            successCount += batchResult.SuccessCount;
            failedRowsLog.AddRange(batchResult.Failures);
        }

        _logger.LogInformation(
            "Bulk import completed for tenant {TenantId}: processed={ProcessedCount}, success={SuccessCount}, failed={FailedCount}.",
            tenantId,
            processedCount,
            successCount,
            failedRowsLog.Count);

        return new BulkImportResultDto
        {
            ProcessedCount = processedCount,
            SuccessCount = successCount,
            FailedRowsLog = failedRowsLog
        };
    }

    private async Task<BatchUpsertResult> UpsertBatchAsync(IReadOnlyList<ParsedProductRow> rows, int tenantId)
    {
        var failures = new List<string>();
        var productNames = rows
            .Select(row => row.ProductName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await using IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync();

        try
        {
            // Tracked load: entities in this batch are mutated and persisted inside the transaction.
            var existingProducts = await _db.Products
                .Where(product => product.TenantId == tenantId && productNames.Contains(product.ProductName))
                .ToDictionaryAsync(product => product.ProductName, StringComparer.OrdinalIgnoreCase);

            var batchSuccess = 0;

            foreach (var row in rows)
            {
                if (existingProducts.TryGetValue(row.ProductName, out var existing))
                {
                    existing.StockQuantity = row.StockQuantity;
                    existing.RetailPrice = row.RetailPrice;
                    existing.LowStockThreshold = row.LowStockThreshold;
                }
                else
                {
                    var created = new Product
                    {
                        TenantId = tenantId,
                        ProductName = row.ProductName,
                        StockQuantity = row.StockQuantity,
                        RetailPrice = row.RetailPrice,
                        LowStockThreshold = row.LowStockThreshold,
                        CreatedAt = DateTime.UtcNow
                    };

                    _db.Products.Add(created);
                    existingProducts[row.ProductName] = created;
                }

                batchSuccess++;
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return new BatchUpsertResult(batchSuccess, failures);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Database persistence failed inside bulk import batch for tenant {TenantId}.", tenantId);

            var firstRow = rows[0].RowNumber;
            var lastRow = rows[^1].RowNumber;
            failures.Add($"Rows {firstRow}-{lastRow}: batch transaction failed — {ex.Message}");

            return new BatchUpsertResult(0, failures);
        }
    }

    private static bool IsHeaderRow(IExcelDataReader reader)
    {
        var firstCell = reader.GetValue(0)?.ToString()?.Trim() ?? string.Empty;
        return firstCell.Equals("ProductName", StringComparison.OrdinalIgnoreCase);
    }

    private static ParsedProductRow ParseRow(IExcelDataReader reader, int rowNumber)
    {
        var productName = reader.GetValue(0)?.ToString()?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(productName))
        {
            throw new FormatException("ProductName is required.");
        }

        if (productName.Length > 250)
        {
            throw new FormatException("ProductName exceeds 250 characters.");
        }

        if (!TryParseInt(reader.GetValue(1), out var stockQuantity) || stockQuantity < 0)
        {
            throw new FormatException("StockQuantity must be a non-negative integer.");
        }

        if (!TryParseDecimal(reader.GetValue(2), out var retailPrice) || retailPrice < 0)
        {
            throw new FormatException("RetailPrice must be a non-negative decimal.");
        }

        var lowStockThreshold = 5;
        var thresholdCell = reader.GetValue(3);
        if (thresholdCell is not null && !string.IsNullOrWhiteSpace(thresholdCell.ToString()))
        {
            if (!TryParseInt(thresholdCell, out lowStockThreshold) || lowStockThreshold < 0)
            {
                throw new FormatException("LowStockThreshold must be a non-negative integer.");
            }
        }

        return new ParsedProductRow(rowNumber, productName, stockQuantity, retailPrice, lowStockThreshold);
    }

    private static bool TryParseInt(object? value, out int result)
    {
        result = 0;
        if (value is null)
        {
            return false;
        }

        return value switch
        {
            int intValue => Assign(intValue, out result),
            long longValue => Assign(longValue, out result),
            double doubleValue => Assign(doubleValue, out result),
            decimal decimalValue => Assign(decimalValue, out result),
            _ => int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out result)
        };
    }

    private static bool TryParseDecimal(object? value, out decimal result)
    {
        result = 0m;
        if (value is null)
        {
            return false;
        }

        return value switch
        {
            decimal decimalValue => Assign(decimalValue, out result),
            double doubleValue => Assign(doubleValue, out result),
            float floatValue => Assign(floatValue, out result),
            int intValue => Assign(intValue, out result),
            long longValue => Assign(longValue, out result),
            _ => decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Number, CultureInfo.InvariantCulture, out result)
        };
    }

    private static bool Assign<T>(T value, out int result) where T : notnull
    {
        try
        {
            result = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            result = 0;
            return false;
        }
    }

    private static bool Assign<T>(T value, out decimal result) where T : notnull
    {
        try
        {
            result = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            result = 0m;
            return false;
        }
    }

    private sealed record ParsedProductRow(
        int RowNumber,
        string ProductName,
        int StockQuantity,
        decimal RetailPrice,
        int LowStockThreshold);

    private sealed record BatchUpsertResult(int SuccessCount, List<string> Failures);
}
