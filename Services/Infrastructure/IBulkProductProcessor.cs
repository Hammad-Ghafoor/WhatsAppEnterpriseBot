using WhatsAppEnterpriseBot.Dtos.Bulk;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// High-performance stream processor for PRD Use Case 3: Excel bulk product onboarding.
/// </summary>
public interface IBulkProductProcessor
{
    /// <summary>
    /// Reads an Excel stream row-by-row and upserts products for the given tenant.
    /// </summary>
    Task<BulkImportResultDto> ProcessExcelStreamAsync(Stream fileStream, int tenantId);
}
