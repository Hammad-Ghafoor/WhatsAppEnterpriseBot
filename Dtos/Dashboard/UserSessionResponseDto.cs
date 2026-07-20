using WhatsAppEnterpriseBot.Models.Enums;

namespace WhatsAppEnterpriseBot.Dtos.Dashboard;

public sealed class UserSessionResponseDto
{
    public string WhatsAppNumber { get; init; } = string.Empty;

    public SessionState CurrentState { get; init; }

    public DateTime LastUpdatedAt { get; init; }
}
