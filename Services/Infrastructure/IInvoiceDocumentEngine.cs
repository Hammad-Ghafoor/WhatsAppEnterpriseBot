using WhatsAppEnterpriseBot.Models;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// In-memory PDF invoice renderer (PRD document engine) backed by QuestPDF.
/// </summary>
public interface IInvoiceDocumentEngine
{
    /// <summary>
    /// Renders a tenant-branded invoice PDF entirely in memory.
    /// </summary>
    /// <param name="invoiceObject">
    /// Invoice graph with <see cref="Invoice.Tenant"/> and line items
    /// (<see cref="InvoiceItem.Product"/> recommended for product names).
    /// </param>
    Task<byte[]> GenerateInvoicePdfAsync(Invoice invoiceObject);
}
