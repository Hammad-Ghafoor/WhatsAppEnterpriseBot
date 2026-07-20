namespace WhatsAppEnterpriseBot.Models.Enums;

/// <summary>
/// Conversational session states for the WhatsApp routing fallback machine (PRD Section 6).
/// </summary>
public enum SessionState
{
    Idle,
    AwaitingChoice,
    AwaitingBill
}
