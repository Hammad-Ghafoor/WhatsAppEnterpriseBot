namespace WhatsAppEnterpriseBot.Dtos.Reports;

/// <summary>
/// Single invoice row for the period ledger export sheet.
/// </summary>
public sealed class InvoiceLedgerRowDto
{
    public int InvoiceId { get; init; }
    public string CustomerPhone { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public decimal TaxAmount { get; init; }
    public decimal Subtotal { get; init; }
    public decimal GrandTotal { get; init; }
}
