using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppEnterpriseBot.Data;
using WhatsAppEnterpriseBot.Dtos.Dashboard;

namespace WhatsAppEnterpriseBot.Controllers;

[ApiController]
[Route("api/v1/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(AppDbContext db, ILogger<DashboardController> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Returns tenant-scoped revenue, product movement, and current low-stock indicators.
    /// </summary>
    [HttpGet("analytics")]
    [ProducesResponseType(typeof(TenantAnalyticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TenantAnalyticsDto>> GetAnalytics([FromQuery] int tenantId)
    {
        if (tenantId <= 0)
        {
            return BadRequest("tenantId must be a positive integer.");
        }

        _logger.LogInformation("Dashboard analytics requested for tenant {TenantId}.", tenantId);

        var totalSalesVolume = await _db.Invoices
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantId)
            .SumAsync(invoice => (decimal?)invoice.TotalAmount) ?? 0m;

        var topSellingProducts = await _db.InvoiceItems
            .AsNoTracking()
            .Where(ii => ii.Invoice.TenantId == tenantId)
            .GroupBy(ii => new { ii.ProductId, ii.Product.ProductName })
            .Select(g => new TopSellingProductDto
            {
                ProductId = g.Key.ProductId,
                ProductName = g.Key.ProductName,
                QuantitySold = g.Sum(x => x.Quantity),
                SalesVolume = g.Sum(x => x.Quantity * x.UnitPrice)
            })
            .OrderByDescending(p => p.SalesVolume)
            .Take(5)
            .ToListAsync();

        var stockWarnings = await _db.Products
            .AsNoTracking()
            .Where(product =>
                product.TenantId == tenantId
                && product.StockQuantity <= product.LowStockThreshold)
            .OrderBy(product => product.StockQuantity)
            .ThenBy(product => product.ProductName)
            .Select(product => new StockWarningDto
            {
                ProductId = product.ProductId,
                ProductName = product.ProductName,
                StockQuantity = product.StockQuantity,
                LowStockThreshold = product.LowStockThreshold
            })
            .ToListAsync();

        return Ok(new TenantAnalyticsDto
        {
            TenantId = tenantId,
            TotalSalesVolume = totalSalesVolume,
            TopSellingProducts = topSellingProducts,
            StockWarnings = stockWarnings
        });
    }

    /// <summary>
    /// Returns tenant-scoped live customer session state for dashboard audit visibility.
    /// </summary>
    [HttpGet("sessions")]
    [ProducesResponseType(typeof(IReadOnlyList<UserSessionResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<UserSessionResponseDto>>> GetSessions([FromQuery] int tenantId)
    {
        if (tenantId <= 0)
        {
            return BadRequest("tenantId must be a positive integer.");
        }

        _logger.LogInformation("Dashboard sessions requested for tenant {TenantId}.", tenantId);

        var sessions = await _db.UserSessions
            .AsNoTracking()
            .Where(session => session.TenantId == tenantId)
            .OrderByDescending(session => session.LastUpdatedAt)
            .Select(session => new UserSessionResponseDto
            {
                WhatsAppNumber = session.WhatsAppNumber,
                CurrentState = session.CurrentState,
                LastUpdatedAt = session.LastUpdatedAt
            })
            .ToListAsync();

        return Ok(sessions);
    }
}
