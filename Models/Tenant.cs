using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WhatsAppEnterpriseBot.Models.Attributes;
using WhatsAppEnterpriseBot.Models.Enums;

namespace WhatsAppEnterpriseBot.Models;

/// <summary>
/// Global tenant register. All monetary values for child entities are denominated in <see cref="Currency"/>.
/// </summary>
[Table("Tenants")]
public class Tenant
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("TenantId")]
    public int TenantId { get; set; }

    [Required]
    [MaxLength(150)]
    public string BusinessName { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string OwnerName { get; set; } = string.Empty;

    /// <summary>
    /// Owner WhatsApp number stored in strict E.164 format (+countryCode + subscriber).
    /// </summary>
    [Required]
    [MaxLength(E164PhoneAttribute.MaxLength)]
    [E164Phone]
    public string OwnerWhatsApp { get; set; } = string.Empty;

    /// <summary>
    /// Global currency marker for POS billing, invoice PDF formatting, and all child monetary columns.
    /// </summary>
    [Required]
    [MaxLength(SupportedCurrencyAttribute.MaxLength)]
    [SupportedCurrency]
    public string Currency { get; set; } = SupportedCurrencyAttribute.Default;

    [Required]
    [MaxLength(20)]
    public AccountStatus AccountStatus { get; set; } = AccountStatus.Trial;

    /// <summary>
    /// One-time token for WhatsApp activation handshake (Use Case 1). Cleared after successful activation.
    /// </summary>
    [MaxLength(64)]
    public string? ActivationToken { get; set; }

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime TrialEndsAt { get; set; }

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime SubscriptionExpiresAt { get; set; }

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Product> Products { get; set; } = new List<Product>();

    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
