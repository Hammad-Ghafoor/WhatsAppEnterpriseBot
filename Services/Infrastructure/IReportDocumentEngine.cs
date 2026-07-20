using WhatsAppEnterpriseBot.Dtos.Reports;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// In-memory Excel (.xlsx) compiler for tenant sales and profit/loss period reports.
/// </summary>
public interface IReportDocumentEngine
{
    /// <summary>
    /// Builds a styled workbook, persists it under wwwroot/reports, and returns the public HTTP URL.
    /// </summary>
    Task<string> GenerateAndPersistSalesReportAsync(
        int tenantId,
        PeriodSalesReportDto summary,
        IReadOnlyList<InvoiceLedgerRowDto> ledgerRows,
        string currency,
        DateTime fromDate,
        DateTime toDate);
}
