using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using WhatsAppEnterpriseBot.Models.Enums;

namespace WhatsAppEnterpriseBot.Models;

/// <summary>
/// Persisted live session tracking for dashboard audit and routing visibility.
/// </summary>
[Table("UserSessions")]
public class UserSession
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int UserSessionId { get; set; }

    [Required]
    public int TenantId { get; set; }

    [ForeignKey(nameof(TenantId))]
    public Tenant Tenant { get; set; } = null!;

    [Required]
    [MaxLength(30)]
    public string WhatsAppNumber { get; set; } = string.Empty;

    [Required]
    [MaxLength(20)]
    public SessionState CurrentState { get; set; } = SessionState.Idle;

    [Required]
    [Column(TypeName = "datetime2")]
    public DateTime LastUpdatedAt { get; set; } = DateTime.UtcNow;
}
