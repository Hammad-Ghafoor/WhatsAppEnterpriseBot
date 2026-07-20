using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WhatsAppEnterpriseBot.Models;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// Stateless, thread-safe QuestPDF renderer for enterprise invoice documents.
/// All output is produced in-memory via <see cref="MemoryStream"/> without disk I/O.
/// </summary>
public sealed class InvoiceDocumentEngine : IInvoiceDocumentEngine
{
    private readonly ILogger<InvoiceDocumentEngine> _logger;

    public InvoiceDocumentEngine(ILogger<InvoiceDocumentEngine> logger)
    {
        _logger = logger;
    }

    public Task<byte[]> GenerateInvoicePdfAsync(Invoice invoiceObject)
    {
        ArgumentNullException.ThrowIfNull(invoiceObject);

        if (invoiceObject.Items is null || invoiceObject.Items.Count == 0)
        {
            throw new ArgumentException("Invoice must contain at least one line item.", nameof(invoiceObject));
        }

        var businessName = invoiceObject.Tenant?.BusinessName ?? "Business";
        var currency = invoiceObject.Tenant?.Currency ?? "PKR";
        var lineItems = invoiceObject.Items.ToList();

        _logger.LogInformation(
            "Generating invoice PDF in memory for InvoiceId={InvoiceId}, TenantId={TenantId}, LineItems={LineItemCount}.",
            invoiceObject.InvoiceId,
            invoiceObject.TenantId,
            lineItems.Count);

        using var memoryStream = new MemoryStream();

        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(style => style.FontSize(10).FontColor(Colors.Grey.Darken3));

                page.Header().Element(header => ComposeHeader(header, businessName, invoiceObject));
                page.Content().Element(content => ComposeLineItemsTable(content, lineItems, currency));
                page.Footer().Element(footer => ComposeFooter(footer, invoiceObject, currency));
            });
        }).GeneratePdf(memoryStream);

        var pdfBytes = memoryStream.ToArray();

        _logger.LogInformation(
            "Invoice PDF generated for InvoiceId={InvoiceId}. Size={PdfSizeBytes} bytes.",
            invoiceObject.InvoiceId,
            pdfBytes.Length);

        return Task.FromResult(pdfBytes);
    }

    private static void ComposeHeader(IContainer container, string businessName, Invoice invoice)
    {
        container.Column(column =>
        {
            column.Spacing(4);

            column.Item().Text(businessName)
                .FontSize(20)
                .SemiBold()
                .FontColor(Colors.Black);

            column.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            column.Item().Row(row =>
            {
                row.RelativeItem().Column(left =>
                {
                    left.Item().Text("INVOICE").FontSize(12).SemiBold().FontColor(Colors.Grey.Darken2);
                    left.Item().Text($"Invoice #: {invoice.InvoiceId}").FontSize(10);
                });

                row.ConstantItem(180).AlignRight().Column(right =>
                {
                    right.Item().Text("Date").FontSize(10).SemiBold().FontColor(Colors.Grey.Darken2);
                    right.Item().Text(invoice.CreatedAt.ToString("dd MMM yyyy HH:mm")).FontSize(10);
                    right.Item().PaddingTop(4).Text("Customer").FontSize(10).SemiBold().FontColor(Colors.Grey.Darken2);
                    right.Item().Text(invoice.CustomerPhone).FontSize(10);
                });
            });
        });
    }

    private static void ComposeLineItemsTable(IContainer container, IReadOnlyList<InvoiceItem> lineItems, string currency)
    {
        container.PaddingVertical(16).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(4);
                columns.RelativeColumn(1);
                columns.RelativeColumn(2);
                columns.RelativeColumn(2);
            });

            table.Header(header =>
            {
                static IContainer HeaderCell(IContainer cell) =>
                    cell.DefaultTextStyle(style => style.SemiBold().FontColor(Colors.White))
                        .Background(Colors.Grey.Darken3)
                        .PaddingVertical(8)
                        .PaddingHorizontal(6);

                header.Cell().Element(HeaderCell).Text("Product Name");
                header.Cell().Element(HeaderCell).AlignCenter().Text("Qty");
                header.Cell().Element(HeaderCell).AlignRight().Text($"Unit Price ({currency})");
                header.Cell().Element(HeaderCell).AlignRight().Text($"Line Total ({currency})");
            });

            foreach (var item in lineItems)
            {
                var productName = item.Product?.ProductName ?? $"Product #{item.ProductId}";
                var lineTotal = item.LineTotal;

                static IContainer BodyCell(IContainer cell) =>
                    cell.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).PaddingVertical(8).PaddingHorizontal(6);

                table.Cell().Element(BodyCell).Text(productName);
                table.Cell().Element(BodyCell).AlignCenter().Text(item.Quantity.ToString());
                table.Cell().Element(BodyCell).AlignRight().Text(FormatMoney(item.UnitPrice));
                table.Cell().Element(BodyCell).AlignRight().Text(FormatMoney(lineTotal));
            }
        });
    }

    private static void ComposeFooter(IContainer container, Invoice invoice, string currency)
    {
        var subTotal = invoice.Items?.Sum(item => item.LineTotal) ?? (invoice.TotalAmount - invoice.TaxAmount);
        var taxLabel = ResolveTaxLabel(currency, invoice.TaxRate);

        container.Column(column =>
        {
            column.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            column.Item().PaddingTop(12).Row(row =>
            {
                row.RelativeItem().AlignLeft().Text("Thank you for your business.")
                    .Italic()
                    .FontSize(10)
                    .FontColor(Colors.Grey.Darken1);

                row.ConstantItem(260).AlignRight().Column(totals =>
                {
                    AppendSummaryLine(totals, "Subtotal", $"{currency} {FormatMoney(subTotal)}");
                    AppendSummaryLine(totals, taxLabel, $"{currency} {FormatMoney(invoice.TaxAmount)}");

                    totals.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

                    totals.Item().PaddingTop(6).Row(grandTotalRow =>
                    {
                        grandTotalRow.RelativeItem().Text("Grand Total")
                            .FontSize(12)
                            .SemiBold()
                            .FontColor(Colors.Grey.Darken3);

                        grandTotalRow.RelativeItem().AlignRight().Text($"{currency} {FormatMoney(invoice.TotalAmount)}")
                            .FontSize(14)
                            .SemiBold()
                            .FontColor(Colors.Black);
                    });
                });
            });

            column.Item().PaddingTop(16).AlignCenter()
                .DefaultTextStyle(style => style.FontSize(9).FontColor(Colors.Grey.Medium))
                .Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
        });
    }

    private static void AppendSummaryLine(ColumnDescriptor column, string label, string value)
    {
        column.Item().PaddingTop(2).Row(row =>
        {
            row.RelativeItem().Text(label)
                .FontSize(10)
                .FontColor(Colors.Grey.Darken2);

            row.RelativeItem().AlignRight().Text(value)
                .FontSize(10)
                .FontColor(Colors.Grey.Darken3);
        });
    }

    /// <summary>
    /// Renders a regional tax label, e.g. "GST (18%)" for PKR or "VAT (5%)" for AED.
    /// </summary>
    private static string ResolveTaxLabel(string currency, decimal taxRate)
    {
        var taxName = currency.Trim().ToUpperInvariant() switch
        {
            "PKR" or "INR" => "GST",
            "AED" or "SAR" or "GBP" or "EUR" => "VAT",
            _ => "Tax"
        };

        return $"{taxName} ({taxRate:0.##}%)";
    }

    private static string FormatMoney(decimal amount) => amount.ToString("N2");
}
