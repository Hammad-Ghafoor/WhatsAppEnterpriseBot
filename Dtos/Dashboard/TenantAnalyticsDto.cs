namespace WhatsAppEnterpriseBot.Dtos.Dashboard;

public sealed class TenantAnalyticsDto
{
    public int TenantId { get; init; }

    public decimal TotalSalesVolume { get; init; }

    public IReadOnlyList<TopSellingProductDto> TopSellingProducts { get; init; } = [];

    public IReadOnlyList<StockWarningDto> StockWarnings { get; init; } = [];
}

public sealed class TopSellingProductDto
{
    public int ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public int QuantitySold { get; init; }

    public decimal SalesVolume { get; init; }
}

public sealed class StockWarningDto
{
    public int ProductId { get; init; }

    public string ProductName { get; init; } = string.Empty;

    public int StockQuantity { get; init; }

    public int LowStockThreshold { get; init; }
}
