namespace WhatsAppEnterpriseBot.Dtos.Bulk;

/// <summary>
/// Aggregated outcome for a tenant-scoped Excel product bulk import stream.
/// </summary>
public sealed class BulkImportResultDto
{
    public int ProcessedCount { get; init; }

    public int SuccessCount { get; init; }

    public IReadOnlyList<string> FailedRowsLog { get; init; } = [];
}
