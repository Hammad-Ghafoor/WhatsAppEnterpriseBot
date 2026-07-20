using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WhatsAppEnterpriseBot.Models.Attributes;

namespace WhatsAppEnterpriseBot.Models;

/// <summary>
/// Partitioned invoice record. <see cref="TotalAmount"/> is denominated in the owning tenant's currency.
/// </summary>
[Table("Invoices")]
public class Invoice
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("InvoiceId")]
    public int InvoiceId { get; set; }

    [Required]
    public int TenantId { get; set; }

    [ForeignKey(nameof(TenantId))]
    public Tenant Tenant { get; set; } = null!;

    /// <summary>
    /// Customer WhatsApp number in strict E.164 format for regional delivery of the invoice link.
    /// </summary>
    [Required]
    [MaxLength(E164PhoneAttribute.MaxLength)]
    [E164Phone]
    public string CustomerPhone { get; set; } = string.Empty;

    /// <summary>
    /// Applied tax percentage rate (e.g. 18 for 18% GST, 5 for 5% VAT). Stored for audit reproducibility.
    /// </summary>
    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(typeof(decimal), "0", "100")]
    public decimal TaxRate { get; set; } = 0;

    /// <summary>
    /// Absolute calculated tax value in the owning tenant's <see cref="Tenant.Currency"/> (subtotal × rate).
    /// </summary>
    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal TaxAmount { get; set; } = 0;

    /// <summary>
    /// Invoice grand total (subtotal + tax) in the owning tenant's <see cref="Tenant.Currency"/>.
    /// </summary>
    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal TotalAmount { get; set; }

    [MaxLength(500)]
    public string? InvoicePublicUrl { get; set; }

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
}
