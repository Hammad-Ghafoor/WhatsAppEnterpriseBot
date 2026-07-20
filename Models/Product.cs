using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WhatsAppEnterpriseBot.Models;

/// <summary>
/// Tenant-scoped inventory item. <see cref="RetailPrice"/> is stored in the parent tenant's currency.
/// </summary>
[Table("Products")]
public class Product
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("ProductId")]
    public int ProductId { get; set; }

    [Required]
    public int TenantId { get; set; }

    [ForeignKey(nameof(TenantId))]
    public Tenant Tenant { get; set; } = null!;

    [Required]
    [MaxLength(250)]
    public string ProductName { get; set; } = string.Empty;

    [Required]
    public int StockQuantity { get; set; } = 0;

    /// <summary>
    /// Unit retail price in the owning tenant's <see cref="Tenant.Currency"/>.
    /// </summary>
    [Required]
    [Column(TypeName = "decimal(18,2)")]
    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal RetailPrice { get; set; }

    [Required]
    [Range(0, int.MaxValue)]
    public int LowStockThreshold { get; set; } = 5;

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<InvoiceItem> InvoiceItems { get; set; } = new List<InvoiceItem>();
}
