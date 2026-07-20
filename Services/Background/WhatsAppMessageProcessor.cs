using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using WhatsAppEnterpriseBot.Data;
using WhatsAppEnterpriseBot.Dtos.Reports;
using WhatsAppEnterpriseBot.Models;
using WhatsAppEnterpriseBot.Models.Enums;

using WhatsAppEnterpriseBot.Services.Infrastructure;

namespace WhatsAppEnterpriseBot.Services.Background;

/// <summary>
/// Hangfire-backed processor implementing PRD Use Cases (Section 4) and the routing state machine (Section 6).
/// </summary>
public class WhatsAppMessageProcessor : IWhatsAppMessageProcessor
{
    private readonly AppDbContext _db;
    private readonly IWhatsAppSessionStore _sessionStore;
    private readonly IWhatsAppGraphApiClient _graphApiClient;
    private readonly IBulkProductProcessor _bulkProductProcessor;
    private readonly IInvoiceDocumentEngine _invoiceDocumentEngine;
    private readonly IReportDocumentEngine _reportDocumentEngine;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly ILogger<WhatsAppMessageProcessor> _logger;

    public WhatsAppMessageProcessor(
        AppDbContext db,
        IWhatsAppSessionStore sessionStore,
        IWhatsAppGraphApiClient graphApiClient,
        IBulkProductProcessor bulkProductProcessor,
        IInvoiceDocumentEngine invoiceDocumentEngine,
        IReportDocumentEngine reportDocumentEngine,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<WhatsAppMessageProcessor> logger)
    {
        _db = db;
        _sessionStore = sessionStore;
        _graphApiClient = graphApiClient;
        _bulkProductProcessor = bulkProductProcessor;
        _invoiceDocumentEngine = invoiceDocumentEngine;
        _reportDocumentEngine = reportDocumentEngine;
        _environment = environment;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task RouteAndExecuteAsync(string senderPhone, string messageBody, DateTime receivedAtUtc)
    {
        var normalizedBody = messageBody.Trim();
        var ownerPhone = SanitizeIncomingPhone(senderPhone);

        _logger.LogInformation(
            "Routing message: raw input '{RawPhone}' sanitized to '{SanitizedPhone}' for tenant matching at {ReceivedAtUtc:O}",
            senderPhone,
            ownerPhone,
            receivedAtUtc);

        if (WhatsAppCommandParser.TryParseActivate(normalizedBody, out var activationToken))
        {
            await HandleActivateAsync(ownerPhone, activationToken);
            return;
        }

        var tenant = await _db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.OwnerWhatsApp == ownerPhone);

        if (tenant is null)
        {
            if (normalizedBody.StartsWith("Register", StringComparison.OrdinalIgnoreCase))
            {
                await HandleInChatRegistrationAsync(ownerPhone, normalizedBody);
            }
            else
            {
                await HandleUnregisteredFallbackAsync(senderPhone, ownerPhone);
            }

            return;
        }

        if (tenant.AccountStatus is not (AccountStatus.Active or AccountStatus.Trial))
        {
            await SendReplyAsync(
                ownerPhone,
                "Your number is registered but your account is not active. Please contact support.");
            return;
        }

        var session = _sessionStore.GetOrCreate(ownerPhone);

        if (IsBillCommand(normalizedBody))
        {
            await HandleBillCommandBypassAsync(tenant, ownerPhone, session.State, normalizedBody, receivedAtUtc);
            return;
        }

        if (IsReportCommand(normalizedBody))
        {
            if (WhatsAppCommandParser.TryParseReport(normalizedBody, out var fromDate, out var toDate))
            {
                await HandleReportCommandAsync(ownerPhone, tenant, fromDate, toDate);
            }
            else
            {
                await SendReplyAsync(
                    ownerPhone,
                    "❌ *Invalid Report Format!*\n\nPlease reply using:\n`Report, From: yyyy-MM-dd, To: yyyy-MM-dd`\n_(Example: Report, From: 2026-06-01, To: 2026-06-30)_");
            }

            return;
        }

        if (session.State != SessionState.Idle)
        {
            var handled = await HandleSessionStateAsync(tenant, ownerPhone, session, normalizedBody, receivedAtUtc);
            if (handled)
            {
                return;
            }
        }

        await HandleInvalidSyntaxAsync(tenant, ownerPhone);
    }

    private async Task HandleInChatRegistrationAsync(string sanitizedPhone, string messageBody)
    {
        try
        {
            var parts = messageBody.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
            {
                await SendReplyAsync(
                    sanitizedPhone,
                    "❌ *Invalid Format!*\n\nTo register your business via chat, please reply in the following format:\n`Register, Business Name, Your Name`");
                return;
            }

            var businessName = parts[1];
            var ownerName = parts[2];

            if (businessName.Length is 0 or > 150 || ownerName.Length is 0 or > 100)
            {
                await SendReplyAsync(
                    sanitizedPhone,
                    "❌ *Invalid Format!*\n\nTo register your business via chat, please reply in the following format:\n`Register, Business Name, Your Name`");
                return;
            }

            var phoneAlreadyRegistered = await _db.Tenants
                .AsNoTracking()
                .AnyAsync(t => t.OwnerWhatsApp == sanitizedPhone);
            if (phoneAlreadyRegistered)
            {
                _logger.LogWarning(
                    "In-chat registration rejected: phone '{SanitizedPhone}' is already registered.",
                    sanitizedPhone);
                await SendReplyAsync(
                    sanitizedPhone,
                    "Your phone number is already registered. You can start billing immediately.");
                return;
            }

            var now = DateTime.UtcNow;
            var tenant = new Tenant
            {
                OwnerWhatsApp = sanitizedPhone,
                BusinessName = businessName,
                OwnerName = ownerName,
                Currency = "PKR",
                CreatedAt = now,
                AccountStatus = AccountStatus.Active,
                TrialEndsAt = now.AddDays(14),
                SubscriptionExpiresAt = now.AddDays(365)
            };

            _db.Tenants.Add(tenant);
            await _db.SaveChangesAsync();

            _sessionStore.SetState(sanitizedPhone, SessionState.Idle);

            _logger.LogInformation(
                "In-chat registration completed for tenant {TenantId}, business '{BusinessName}', owner '{OwnerName}'.",
                tenant.TenantId,
                businessName,
                ownerName);

            await SendReplyAsync(
                sanitizedPhone,
                $"🎉 *Registration Successful!*\n\nWelcome *{ownerName}*! Your business *{businessName}* has been successfully registered.\n\nYou can now start processing billing commands immediately. For example, try sending:\n`Bill Laptop, Qty: 1, +923000000000`");
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(
                ex,
                "In-chat registration failed while persisting tenant for phone '{SanitizedPhone}'.",
                sanitizedPhone);
            await SendReplyAsync(
                sanitizedPhone,
                "Registration could not be saved due to a system error. Please try again shortly.");
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected error during in-chat registration for phone '{SanitizedPhone}'.",
                sanitizedPhone);
            await SendReplyAsync(
                sanitizedPhone,
                "Registration could not be completed due to a system error. Please try again shortly.");
        }
    }

    private async Task HandleUnregisteredFallbackAsync(string originalPhone, string sanitizedPhone)
    {
        try
        {
            var baseUrl = (_configuration["App:PublicBaseUrl"] ?? "https://localhost:7089").TrimEnd('/');
            var mvcRegisterUrl = $"{baseUrl}/Tenants/Register?phone={Uri.EscapeDataString(sanitizedPhone)}";

            _logger.LogInformation(
                "Unregistered fallback sent to phone '{SanitizedPhone}' (raw '{OriginalPhone}'). Register URL: {RegisterUrl}",
                sanitizedPhone,
                originalPhone,
                mvcRegisterUrl);

            await SendReplyAsync(
                sanitizedPhone,
                "👋 *Welcome to WhatsApp Business Automation Suite!*\n\n" +
                "Your phone number is not registered in our multi-tenant network. You can easily register your account using one of the two methods below:\n\n" +
                "1️⃣ *Via Chat (Instant Onboarding):*\n" +
                "Reply directly to this chat using this exact format:\n" +
                "`Register, Business Name, Your Name`\n" +
                "_(Example: Register, Malik Electronics, Kamran)_\n\n" +
                "2️⃣ *Via Web Dashboard (Detailed Setup):*\n" +
                "Click the link below to configure your business profile and inventory on our portal:\n" +
                mvcRegisterUrl);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to send unregistered fallback for phone '{SanitizedPhone}' (raw '{OriginalPhone}').",
                sanitizedPhone,
                originalPhone);
        }
    }

    public async Task RouteAndExecuteDocumentAsync(string fromNumber, string mediaId, int tenantId, DateTime timestamp)
    {
        var ownerPhone = SanitizeIncomingPhone(fromNumber);

        _logger.LogInformation(
            "Routing document bulk onboarding: mediaId={MediaId}, tenantId={TenantId}, timestamp={Timestamp:O}",
            mediaId,
            tenantId,
            timestamp);

        try
        {
            await using var excelStream = await _graphApiClient.DownloadMediaStreamAsync(mediaId);
            var result = await _bulkProductProcessor.ProcessExcelStreamAsync(excelStream, tenantId);

            _logger.LogInformation(
                "Bulk onboarding result for tenant {TenantId}: ProcessedCount={ProcessedCount}, SuccessCount={SuccessCount}.",
                tenantId,
                result.ProcessedCount,
                result.SuccessCount);

            var failedRows = result.ProcessedCount - result.SuccessCount;
            await SendGraphApiMessageSafelyAsync(
                ownerPhone,
                $"*Bulk Onboarding Complete!*\n\n• Total Rows Processed: {result.ProcessedCount}\n• Successfully Mapped/Updated: {result.SuccessCount}\n• Failed Rows: {failedRows}",
                operationName: "bulk-onboarding-success-notification");
        }
        catch (Exception ex) when (IsTransientGraphApiFailure(ex))
        {
            LogTransientGraphApiFailure(
                ex,
                operationName: "bulk-document-import",
                recipientPhone: ownerPhone,
                mediaId: mediaId,
                tenantId: tenantId);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Bulk document import failed for tenant {TenantId}, mediaId {MediaId}.",
                tenantId,
                mediaId);

            await SendGraphApiMessageSafelyAsync(
                ownerPhone,
                "❌ *Bulk Import Failed:* An internal processing error occurred while parsing your document.",
                operationName: "bulk-onboarding-failure-notification");
        }
    }

    private static bool IsTransientGraphApiFailure(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException { CancellationToken.IsCancellationRequested: false };

    private void LogTransientGraphApiFailure(
        Exception ex,
        string operationName,
        string? recipientPhone = null,
        string? mediaId = null,
        int? tenantId = null)
    {
        _logger.LogWarning(
            ex,
            "Transient Meta Graph API fault during {OperationName}. Recipient={RecipientPhone}, MediaId={MediaId}, TenantId={TenantId}. Hangfire will retry the background job.",
            operationName,
            recipientPhone ?? "n/a",
            mediaId ?? "n/a",
            tenantId);
    }

    /// <summary>
    /// Permanent live-environment sanitizer: strips '+' so webhook E.164 matches DB storage format.
    /// </summary>
    private static string SanitizeIncomingPhone(string phone) =>
        phone.Replace("+", string.Empty).Trim();

    private static bool IsBillCommand(string messageBody) =>
        messageBody.StartsWith("Bill ", StringComparison.OrdinalIgnoreCase);

    private static bool IsReportCommand(string messageBody) =>
        messageBody.StartsWith("Report", StringComparison.OrdinalIgnoreCase);

    private async Task HandleReportCommandAsync(
        string sanitizedPhone,
        Tenant tenant,
        DateTime fromDate,
        DateTime toDate)
    {
        if (fromDate > toDate)
        {
            await SendReplyAsync(
                sanitizedPhone,
                "❌ *Invalid Date Range!* The 'From' date cannot be after the 'To' date.");
            return;
        }

        var inclusiveDayCount = (toDate.Date - fromDate.Date).Days + 1;
        if (inclusiveDayCount > 366)
        {
            await SendReplyAsync(
                sanitizedPhone,
                "❌ *Date Range Too Large!* Please request a period of 366 days or fewer.");
            return;
        }

        if (toDate.Date > DateTime.UtcNow.Date)
        {
            await SendReplyAsync(
                sanitizedPhone,
                "❌ *Invalid Date Range!* The report end date cannot be in the future.");
            return;
        }

        var periodEndExclusive = toDate.Date.AddDays(1);

        try
        {
            var ledgerRows = await _db.Invoices
                .AsNoTracking()
                .Where(i => i.TenantId == tenant.TenantId
                    && i.CreatedAt >= fromDate
                    && i.CreatedAt < periodEndExclusive)
                .OrderBy(i => i.CreatedAt)
                .Select(i => new InvoiceLedgerRowDto
                {
                    InvoiceId = i.InvoiceId,
                    CustomerPhone = i.CustomerPhone,
                    CreatedAt = i.CreatedAt,
                    TaxAmount = i.TaxAmount,
                    Subtotal = i.TotalAmount - i.TaxAmount,
                    GrandTotal = i.TotalAmount
                })
                .ToListAsync();

            var invoiceTotals = await _db.Invoices
                .AsNoTracking()
                .Where(i => i.TenantId == tenant.TenantId
                    && i.CreatedAt >= fromDate
                    && i.CreatedAt < periodEndExclusive)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    TotalSales = g.Sum(i => i.TotalAmount),
                    TotalTax = g.Sum(i => i.TaxAmount),
                    TotalInvoicesCount = g.Count()
                })
                .FirstOrDefaultAsync();

            var costRatio = ResolveEstimatedCostRatio();
            var totalCostOfGoods = await _db.InvoiceItems
                .AsNoTracking()
                .Where(ii => ii.Invoice.TenantId == tenant.TenantId
                    && ii.Invoice.CreatedAt >= fromDate
                    && ii.Invoice.CreatedAt < periodEndExclusive)
                .Select(ii => ii.Quantity * ii.Product.RetailPrice * costRatio)
                .SumAsync();

            var totalSales = invoiceTotals?.TotalSales ?? 0m;
            var totalTax = invoiceTotals?.TotalTax ?? 0m;
            var totalInvoicesCount = invoiceTotals?.TotalInvoicesCount ?? 0;
            var netProfit = totalSales - totalTax - totalCostOfGoods;

            var report = new PeriodSalesReportDto
            {
                FromDate = fromDate,
                ToDate = toDate,
                TotalSales = totalSales,
                TotalTax = totalTax,
                TotalCostOfGoods = decimal.Round(totalCostOfGoods, 2, MidpointRounding.AwayFromZero),
                NetProfit = decimal.Round(netProfit, 2, MidpointRounding.AwayFromZero),
                TotalInvoicesCount = totalInvoicesCount
            };

            _logger.LogInformation(
                "Period sales report compiled for tenant {TenantId} ({FromDate:yyyy-MM-dd} to {ToDate:yyyy-MM-dd}): invoices={InvoiceCount}, sales={TotalSales}, tax={TotalTax}, cogs={TotalCostOfGoods}, profit={NetProfit}.",
                tenant.TenantId,
                fromDate,
                toDate,
                report.TotalInvoicesCount,
                report.TotalSales,
                report.TotalTax,
                report.TotalCostOfGoods,
                report.NetProfit);

            var excelPublicUrl = await _reportDocumentEngine.GenerateAndPersistSalesReportAsync(
                tenant.TenantId,
                report,
                ledgerRows,
                tenant.Currency,
                fromDate,
                toDate);

            await SendReplyAsync(
                sanitizedPhone,
                "📊 *Business Performance Report*\n" +
                $"📅 Period: {fromDate:yyyy-MM-dd} to {toDate:yyyy-MM-dd}\n\n" +
                $"🔹 Total Invoices: {report.TotalInvoicesCount}\n" +
                $"🔹 Gross Sales: {tenant.Currency} {report.TotalSales:N2}\n" +
                $"🔹 Tax Collected: {tenant.Currency} {report.TotalTax:N2}\n" +
                "--------------------------------\n" +
                $"💰 *Net Est. Profit: {tenant.Currency} {report.NetProfit:N2}*\n\n" +
                "📁 Your detailed financial ledger spreadsheet has been compiled. Click here to download and view on Excel:\n" +
                excelPublicUrl);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to generate period sales report for tenant {TenantId}, phone '{SanitizedPhone}', range {FromDate:yyyy-MM-dd} to {ToDate:yyyy-MM-dd}.",
                tenant.TenantId,
                sanitizedPhone,
                fromDate,
                toDate);
            await SendReplyAsync(
                sanitizedPhone,
                "❌ *Report Generation Failed:* An internal error occurred while compiling your sales report. Please try again shortly.");
        }
    }

    private decimal ResolveEstimatedCostRatio()
    {
        var configuredRatio = _configuration["Analytics:EstimatedCostRatio"];
        if (!string.IsNullOrWhiteSpace(configuredRatio)
            && decimal.TryParse(configuredRatio, NumberStyles.Number, CultureInfo.InvariantCulture, out var ratio)
            && ratio is >= 0 and <= 1)
        {
            return ratio;
        }

        return 0.70m;
    }

    /// <summary>
    /// Regional statutory tax rate (percent) applied at billing time (PRD Section 4, Use Case 2).
    /// PKR defaults to 18% GST; other currencies default to 0% until dynamic rates are configured.
    /// </summary>
    private decimal ResolveTaxRate(string? currency)
    {
        var configuredRate = _configuration[$"Tax:Rates:{currency}"];
        if (!string.IsNullOrWhiteSpace(configuredRate)
            && decimal.TryParse(configuredRate, NumberStyles.Number, CultureInfo.InvariantCulture, out var rate)
            && rate >= 0)
        {
            return rate;
        }

        return currency?.Trim().ToUpperInvariant() switch
        {
            "PKR" => 18m,
            _ => 0m
        };
    }

    private async Task HandleBillCommandBypassAsync(
        Tenant tenant,
        string ownerPhone,
        SessionState currentState,
        string messageBody,
        DateTime receivedAtUtc)
    {
        _logger.LogInformation(
            "Bill command bypass: detected 'Bill ' prefix while session state is {SessionState}. Skipping strict AwaitingBill state gate.",
            currentState);

        if (!TryParseBillWithLogging(messageBody, out var productName, out var quantity, out var customerPhone))
        {
            _logger.LogWarning(
                "Bill command bypass: RegEx parser rejected message format while session state was {SessionState}.",
                currentState);
            await SendReplyAsync(
                ownerPhone,
                "Invalid bill format. Use: Bill [Product Name], Qty: [Number], [Customer Phone]");
            return;
        }

        _logger.LogInformation(
            "Bill command bypass: RegEx tokens accepted. Entering database transaction block (stock deduction + invoice insert).");

        if (await HandleBillCommandAsync(tenant, ownerPhone, productName, quantity, customerPhone, receivedAtUtc))
        {
            _sessionStore.SetState(ownerPhone, SessionState.Idle);
            _logger.LogInformation(
                "Bill command bypass: transaction committed successfully. Session reset from {PreviousState} to Idle.",
                currentState);
        }
        else
        {
            _logger.LogWarning(
                "Bill command bypass: transaction did not commit. Session remains {SessionState}.",
                currentState);
        }
    }

    private async Task<Tenant?> FindUsableTenantAsync(string ownerPhone)
    {
        _logger.LogInformation(
            "Tenant lookup: sanitized phone '{SanitizedPhone}' passed to EF Core.",
            ownerPhone);

        var tenant = await _db.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.OwnerWhatsApp == ownerPhone);

        if (tenant is null)
        {
            _logger.LogWarning(
                "Tenant lookup: no match for sanitized phone '{SanitizedPhone}'.",
                ownerPhone);
            return null;
        }

        if (tenant.AccountStatus is not (AccountStatus.Active or AccountStatus.Trial))
        {
            _logger.LogWarning("Tenant {TenantId} rejected: status {Status}.", tenant.TenantId, tenant.AccountStatus);
            return null;
        }

        return tenant;
    }

    private async Task HandleActivateAsync(string ownerPhone, string activationToken)
    {
        _logger.LogInformation(
            "Activation lookup: sanitized phone '{SanitizedPhone}' passed to EF Core.",
            ownerPhone);

        // Tracked load: tenant entity is mutated and saved below.
        var tenant = await _db.Tenants
            .FirstOrDefaultAsync(t => t.OwnerWhatsApp == ownerPhone);

        if (tenant is null)
        {
            await SendReplyAsync(ownerPhone, "No pending registration found for this number.");
            return;
        }

        if (!string.Equals(tenant.ActivationToken, activationToken, StringComparison.Ordinal))
        {
            await SendReplyAsync(ownerPhone, "Invalid activation token. Please check and try again.");
            return;
        }

        tenant.AccountStatus = AccountStatus.Active;
        tenant.ActivationToken = null;
        await _db.SaveChangesAsync();

        _sessionStore.SetState(ownerPhone, SessionState.Idle);

        await SendReplyAsync(
            ownerPhone,
            $"Welcome {tenant.BusinessName}! Your account is now active.");

        _logger.LogInformation("Tenant {TenantId} activated via WhatsApp handshake.", tenant.TenantId);
    }

    private async Task<bool> HandleSessionStateAsync(
        Tenant tenant,
        string ownerPhone,
        WhatsAppSession session,
        string messageBody,
        DateTime receivedAtUtc)
    {
        switch (session.State)
        {
            case SessionState.AwaitingChoice:
                if (messageBody == "2")
                {
                    _sessionStore.SetState(ownerPhone, SessionState.AwaitingBill);
                    await SendReplyAsync(
                        ownerPhone,
                        "Send bill in format: Bill [Product Name], Qty: [Number], [Customer Phone]");
                    return true;
                }

                await HandleInvalidSyntaxAsync(tenant, ownerPhone);
                return true;

            case SessionState.AwaitingBill:
                await SendReplyAsync(
                    ownerPhone,
                    "Invalid bill format. Use: Bill [Product Name], Qty: [Number], [Customer Phone]");
                return true;

            default:
                return false;
        }
    }

    private async Task<bool> HandleBillCommandAsync(
        Tenant tenant,
        string ownerPhone,
        string productName,
        int quantity,
        string customerPhone,
        DateTime receivedAtUtc)
    {
        var customerPhoneE164 = PhoneNumberNormalizer.ToE164(customerPhone);
        if (!PhoneNumberNormalizer.IsValidE164(customerPhoneE164))
        {
            await SendReplyAsync(ownerPhone, "Customer phone must be in strict E.164 format (e.g. +923001234567).");
            return false;
        }

        var productProbe = await _db.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenant.TenantId && p.ProductName == productName);

        _logger.LogInformation(
            "DB Product Found: {IsFound} (TenantId: {TenantId}, ProductName: '{ProductName}')",
            productProbe is not null,
            tenant.TenantId,
            productName);

        if (productProbe is null)
        {
            await SendReplyAsync(ownerPhone, $"Product '{productName}' was not found in your inventory.");
            return false;
        }

        if (productProbe.StockQuantity < quantity)
        {
            await SendReplyAsync(
                ownerPhone,
                $"Insufficient stock for '{productName}'. Available: {productProbe.StockQuantity}, requested: {quantity}.");
            return false;
        }

        Invoice? invoice = null;
        decimal totalAmount = 0;
        var committed = false;

        await using IDbContextTransaction transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var product = await _db.Products
                .FirstOrDefaultAsync(p => p.TenantId == tenant.TenantId && p.ProductName == productName)
                ?? throw new InvalidOperationException($"Product '{productName}' disappeared before billing commit.");

            if (product.StockQuantity < quantity)
            {
                throw new InvalidOperationException(
                    $"Insufficient stock for '{productName}'. Available: {product.StockQuantity}, requested: {quantity}.");
            }

            product.StockQuantity -= quantity;

            var unitPrice = product.RetailPrice;
            var subTotal = unitPrice * quantity;

            var taxRate = ResolveTaxRate(tenant.Currency);
            var taxAmount = decimal.Round(subTotal * (taxRate / 100m), 2, MidpointRounding.AwayFromZero);
            totalAmount = subTotal + taxAmount;

            _logger.LogInformation(
                "Tax computation for tenant {TenantId} ({Currency}): subTotal={SubTotal}, taxRate={TaxRate}%, taxAmount={TaxAmount}, grandTotal={TotalAmount}.",
                tenant.TenantId,
                tenant.Currency,
                subTotal,
                taxRate,
                taxAmount,
                totalAmount);

            invoice = new Invoice
            {
                TenantId = tenant.TenantId,
                CustomerPhone = customerPhoneE164,
                TaxRate = taxRate,
                TaxAmount = taxAmount,
                TotalAmount = totalAmount,
                CreatedAt = receivedAtUtc,
                Items =
                [
                    new InvoiceItem
                    {
                        ProductId = product.ProductId,
                        Quantity = quantity,
                        UnitPrice = unitPrice
                    }
                ]
            };

            _db.Invoices.Add(invoice);

            var persistedChanges = await _db.SaveChangesAsync();
            _logger.LogInformation(
                "Database persistence: SaveChangesAsync completed with {PersistedChanges} row(s) for tenant {TenantId}.",
                persistedChanges,
                tenant.TenantId);

            await transaction.CommitAsync();
            committed = true;

            _logger.LogInformation(
                "Database persistence: transaction committed for tenant {TenantId}, invoice {InvoiceId}, product {ProductId}, stock {StockQuantity}.",
                tenant.TenantId,
                invoice.InvoiceId,
                product.ProductId,
                product.StockQuantity);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Database persistence failed inside background worker");
            await SendReplyAsync(ownerPhone, "Billing failed due to a system error. Please try again.");
            return false;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Database persistence failed inside background worker");

            if (ex is InvalidOperationException)
            {
                await SendReplyAsync(ownerPhone, ex.Message);
            }
            else
            {
                await SendReplyAsync(ownerPhone, "Billing failed due to a system error. Please try again.");
            }

            return false;
        }

        if (!committed || invoice is null)
        {
            _logger.LogError(
                "Database persistence aborted: commit flag is {Committed} and invoice is {InvoiceStatus}.",
                committed,
                invoice is null ? "null" : "present");
            return false;
        }

        _logger.LogInformation(
            "Invoice {InvoiceId} created for tenant {TenantId}: {ProductName} x{Quantity} = {TotalAmount} {Currency}",
            invoice.InvoiceId,
            tenant.TenantId,
            productName,
            quantity,
            totalAmount,
            tenant.Currency);

        string? invoicePublicUrl = null;

        try
        {
            var fullInvoice = await _db.Invoices
                .AsNoTracking()
                .Include(i => i.Tenant)
                .Include(i => i.Items).ThenInclude(ii => ii.Product)
                .FirstOrDefaultAsync(i => i.InvoiceId == invoice.InvoiceId);

            if (fullInvoice is null)
            {
                _logger.LogWarning(
                    "Invoice {InvoiceId} was committed but could not be reloaded for PDF generation.",
                    invoice.InvoiceId);
            }
            else
            {
                var pdfBytes = await _invoiceDocumentEngine.GenerateInvoicePdfAsync(fullInvoice);

                _logger.LogInformation(
                    "Successfully compiled QuestPDF binary stream for Invoice {InvoiceId}. Size: {Size} bytes",
                    fullInvoice.InvoiceId,
                    pdfBytes.Length);

                invoicePublicUrl = await PersistInvoicePdfAsync(fullInvoice.InvoiceId, pdfBytes);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "QuestPDF invoice generation or local persistence failed for Invoice {InvoiceId}. Billing commit was not affected.",
                invoice.InvoiceId);
        }

        await SendBillNotificationsAsync(
            tenant,
            ownerPhone,
            customerPhoneE164,
            invoice.InvoiceId,
            invoice.TaxRate,
            invoice.TaxAmount,
            totalAmount,
            invoicePublicUrl);

        return true;
    }

    private async Task<string> PersistInvoicePdfAsync(int invoiceId, byte[] pdfBytes)
    {
        var webRootPath = _environment.WebRootPath;
        if (string.IsNullOrWhiteSpace(webRootPath))
        {
            webRootPath = Path.Combine(_environment.ContentRootPath, "wwwroot");
        }

        var invoicesDirectory = Path.Combine(webRootPath, "invoices");
        Directory.CreateDirectory(invoicesDirectory);

        var fileName = $"invoice_{invoiceId}.pdf";
        var absolutePath = Path.Combine(invoicesDirectory, fileName);
        await File.WriteAllBytesAsync(absolutePath, pdfBytes);

        var relativeUrl = $"/invoices/{fileName}";
        var publicBaseUrl = _configuration["App:PublicBaseUrl"]?.TrimEnd('/');

        var invoicePublicUrl = string.IsNullOrWhiteSpace(publicBaseUrl)
            ? relativeUrl
            : $"{publicBaseUrl}{relativeUrl}";

        _logger.LogInformation(
            "Invoice PDF persisted for Invoice {InvoiceId} at {AbsolutePath}. Public URL: {InvoicePublicUrl}",
            invoiceId,
            absolutePath,
            invoicePublicUrl);

        return invoicePublicUrl;
    }

    private async Task SendBillNotificationsAsync(
        Tenant tenant,
        string ownerPhone,
        string customerPhoneE164,
        int invoiceId,
        decimal taxRate,
        decimal taxAmount,
        decimal totalAmount,
        string? invoicePublicUrl)
    {
        var invoiceLinkText = string.IsNullOrWhiteSpace(invoicePublicUrl)
            ? "PDF link is being prepared."
            : $"View invoice: {invoicePublicUrl}";

        var subTotal = totalAmount - taxAmount;
        var taxLine = taxRate > 0
            ? $"Subtotal: {subTotal:N2} {tenant.Currency}. Tax ({taxRate:0.##}%): {taxAmount:N2} {tenant.Currency}. "
            : string.Empty;

        await SendReplyAsync(
            ownerPhone,
            $"Bill created (Invoice #{invoiceId}). {taxLine}Total: {totalAmount:N2} {tenant.Currency}. {invoiceLinkText}");

        await SendReplyAsync(
            customerPhoneE164,
            $"Your invoice #{invoiceId} from {tenant.BusinessName} is ready. {taxLine}Total: {totalAmount:N2} {tenant.Currency}. {invoiceLinkText}");
    }

    private async Task HandleInvalidSyntaxAsync(Tenant tenant, string ownerPhone)
    {
        _sessionStore.SetState(ownerPhone, SessionState.AwaitingChoice);

        await SendReplyAsync(
            ownerPhone,
            $"Welcome to {tenant.BusinessName} ({tenant.Currency}). Reply with:\n1) Help\n2) Create Bill");

        _logger.LogInformation(
            "Invalid syntax from tenant {TenantId}; session moved to {State}.",
            tenant.TenantId,
            SessionState.AwaitingChoice);
    }

    private bool TryParseBillWithLogging(
        string messageBody,
        out string productName,
        out int quantity,
        out string customerPhone)
    {
        var isMatch = WhatsAppCommandParser.TryParseBill(messageBody, out productName, out quantity, out customerPhone);

        _logger.LogInformation("IsMatch success: {Status}", isMatch);

        if (isMatch)
        {
            _logger.LogInformation(
                "Extracted Product: {ProductName}, Qty: {Quantity}, Customer: {CustomerPhone}",
                productName,
                quantity,
                customerPhone);
        }

        return isMatch;
    }

    /// <summary>
    /// Sends an outbound WhatsApp message. Transient Graph API faults are logged and swallowed
    /// so committed business state is never rolled back by notification delivery failures.
    /// </summary>
    private async Task SendReplyAsync(string recipientPhoneE164, string message) =>
        await SendGraphApiMessageSafelyAsync(recipientPhoneE164, message, operationName: "outbound-reply");

    private async Task SendGraphApiMessageSafelyAsync(
        string recipientPhoneE164,
        string message,
        string operationName)
    {
        try
        {
            var sent = await _graphApiClient.SendMessageAsync(recipientPhoneE164, message);
            if (!sent)
            {
                _logger.LogWarning(
                    "Meta Graph API did not accept outbound message during {OperationName}. Recipient={RecipientPhone}. Local processing was not affected.",
                    operationName,
                    recipientPhoneE164);
            }
        }
        catch (Exception ex) when (IsTransientGraphApiFailure(ex))
        {
            LogTransientGraphApiFailure(
                ex,
                operationName: operationName,
                recipientPhone: recipientPhoneE164);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Non-transient outbound WhatsApp failure during {OperationName}. Recipient={RecipientPhone}. Local processing was not affected.",
                operationName,
                recipientPhoneE164);
        }
    }
}
