using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using System.Globalization;
using WhatsAppEnterpriseBot.Dtos.Reports;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// ClosedXML-backed in-memory Excel compiler for period sales reports.
/// </summary>
public sealed class ReportDocumentEngine : IReportDocumentEngine
{
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ReportDocumentEngine> _logger;

    public ReportDocumentEngine(
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<ReportDocumentEngine> logger)
    {
        _environment = environment;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string> GenerateAndPersistSalesReportAsync(
        int tenantId,
        PeriodSalesReportDto summary,
        IReadOnlyList<InvoiceLedgerRowDto> ledgerRows,
        string currency,
        DateTime fromDate,
        DateTime toDate)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(ledgerRows);

        using var workbook = new XLWorkbook();
        BuildExecutiveSummarySheet(workbook, summary, currency, fromDate, toDate);
        BuildInvoicesLedgerSheet(workbook, ledgerRows, currency);

        var webRootPath = string.IsNullOrWhiteSpace(_environment.WebRootPath)
            ? Path.Combine(_environment.ContentRootPath, "wwwroot")
            : _environment.WebRootPath;

        var reportsDirectory = Path.Combine(webRootPath, "reports");
        Directory.CreateDirectory(reportsDirectory);

        var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var fileName = $"report_tenant_{tenantId}_{timestamp}.xlsx";
        var absolutePath = Path.Combine(reportsDirectory, fileName);

        await using (var fileStream = new FileStream(absolutePath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            workbook.SaveAs(fileStream);
        }

        var relativeUrl = $"/reports/{fileName}";
        var publicBaseUrl = _configuration["App:PublicBaseUrl"]?.TrimEnd('/');
        var publicUrl = string.IsNullOrWhiteSpace(publicBaseUrl)
            ? relativeUrl
            : $"{publicBaseUrl}{relativeUrl}";

        _logger.LogInformation(
            "Sales report workbook persisted for tenant {TenantId} at {AbsolutePath}. Public URL: {PublicUrl}",
            tenantId,
            absolutePath,
            publicUrl);

        return publicUrl;
    }

    private static void BuildExecutiveSummarySheet(
        XLWorkbook workbook,
        PeriodSalesReportDto summary,
        string currency,
        DateTime fromDate,
        DateTime toDate)
    {
        var sheet = workbook.Worksheets.Add("Executive Summary");
        sheet.Column(1).Width = 28;
        sheet.Column(2).Width = 22;

        var titleCell = sheet.Cell(1, 1);
        titleCell.Value = "Business Performance Report";
        titleCell.Style.Font.Bold = true;
        titleCell.Style.Font.FontSize = 16;
        titleCell.Style.Font.FontColor = XLColor.FromHtml("#1F2937");

        sheet.Cell(3, 1).Value = "Reporting Period";
        sheet.Cell(3, 2).Value = $"{fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}";

        var headerRow = 5;
        sheet.Cell(headerRow, 1).Value = "Metric";
        sheet.Cell(headerRow, 2).Value = $"Amount ({currency})";
        sheet.Range(headerRow, 1, headerRow, 2).Style
            .Font.SetBold()
            .Fill.SetBackgroundColor(XLColor.FromHtml("#1F2937"))
            .Font.SetFontColor(XLColor.White);

        WriteSummaryMetric(sheet, 6, "Total Invoices", summary.TotalInvoicesCount.ToString(CultureInfo.InvariantCulture), isNumeric: false);
        WriteSummaryMetric(sheet, 7, "Gross Sales", summary.TotalSales, isNumeric: true);
        WriteSummaryMetric(sheet, 8, "Tax Collected", summary.TotalTax, isNumeric: true);
        WriteSummaryMetric(sheet, 9, "Cost of Goods (Est.)", summary.TotalCostOfGoods, isNumeric: true);

        var profitRow = 11;
        sheet.Cell(profitRow, 1).Value = "Net Estimated Profit";
        sheet.Cell(profitRow, 2).Value = summary.NetProfit;
        sheet.Range(profitRow, 1, profitRow, 2).Style
            .Font.SetBold()
            .Fill.SetBackgroundColor(XLColor.FromHtml("#ECFDF5"))
            .Font.SetFontColor(XLColor.FromHtml("#065F46"));
        sheet.Cell(profitRow, 2).Style.NumberFormat.Format = "#,##0.00";
    }

    private static void WriteSummaryMetric(IXLWorksheet sheet, int row, string label, object value, bool isNumeric)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 2).Value = XLCellValue.FromObject(value);
        if (isNumeric)
        {
            sheet.Cell(row, 2).Style.NumberFormat.Format = "#,##0.00";
        }
    }

    private static void BuildInvoicesLedgerSheet(
        XLWorkbook workbook,
        IReadOnlyList<InvoiceLedgerRowDto> ledgerRows,
        string currency)
    {
        var sheet = workbook.Worksheets.Add("Invoices Ledger");
        sheet.Columns(1, 6).Width = 18;

        var headers = new[]
        {
            "InvoiceId",
            "Customer Phone",
            "Date",
            $"Tax ({currency})",
            $"Subtotal ({currency})",
            $"Grand Total ({currency})"
        };

        for (var column = 0; column < headers.Length; column++)
        {
            var cell = sheet.Cell(1, column + 1);
            cell.Value = headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
            cell.Style.Font.FontColor = XLColor.White;
        }

        var rowIndex = 2;
        foreach (var row in ledgerRows)
        {
            sheet.Cell(rowIndex, 1).Value = row.InvoiceId;
            sheet.Cell(rowIndex, 2).Value = row.CustomerPhone;
            sheet.Cell(rowIndex, 3).Value = row.CreatedAt;
            sheet.Cell(rowIndex, 3).Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
            sheet.Cell(rowIndex, 4).Value = row.TaxAmount;
            sheet.Cell(rowIndex, 5).Value = row.Subtotal;
            sheet.Cell(rowIndex, 6).Value = row.GrandTotal;
            sheet.Range(rowIndex, 4, rowIndex, 6).Style.NumberFormat.Format = "#,##0.00";
            rowIndex++;
        }

        if (ledgerRows.Count > 0)
        {
            sheet.Range(1, 1, rowIndex - 1, 6).SetAutoFilter();
        }
    }
}
