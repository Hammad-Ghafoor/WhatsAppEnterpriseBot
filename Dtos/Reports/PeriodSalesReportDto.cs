namespace WhatsAppEnterpriseBot.Dtos.Reports;

/// <summary>
/// Aggregated sales and profit metrics for a tenant over a date range.
/// </summary>
public sealed class PeriodSalesReportDto
{
    public DateTime FromDate { get; init; }
    public DateTime ToDate { get; init; }
    public decimal TotalSales { get; init; }
    public decimal TotalTax { get; init; }
    public decimal TotalCostOfGoods { get; init; }
    public decimal NetProfit { get; init; }
    public int TotalInvoicesCount { get; init; }
}
