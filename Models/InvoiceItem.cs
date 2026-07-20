using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WhatsAppEnterpriseBot.Models;

/// <summary>
/// Line-item breakdown for a high-volume invoice. <see cref="UnitPrice"/> is snapshotted in the tenant's currency at billing time.
/// </summary>
[Table("InvoiceItems")]
public class InvoiceItem
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("InvoiceItemId")]
    public int InvoiceItemId { get; set; }

    [Required]
    public int InvoiceId { get; set; }

    [ForeignKey(nameof(InvoiceId))]
    public Invoice Invoice { get; set; } = null!;

    [Required]
    public int ProductId { get; set; }

    [ForeignKey(nameof(ProductId))]
    public Product Product { get; set; } = null!;

    [Required]
    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }

    /// <summary>
    /// Per-unit price at time of sale, in the invoice tenant's currency (may differ from current <see cref="Product.RetailPrice"/>).
    /// </summary>
    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Computed line total (Quantity × UnitPrice) in the tenant's currency.
    /// </summary>
    [NotMapped]
    public decimal LineTotal => Quantity * UnitPrice;
}
