namespace WhatsAppEnterpriseBot.Services.Background;

/// <summary>
/// Background worker contract for routing and executing inbound WhatsApp commands off the API thread.
/// </summary>
public interface IWhatsAppMessageProcessor
{
    /// <summary>
    /// Routes an inbound message through tenant validation, session state, command parsing, and business execution.
    /// </summary>
    Task RouteAndExecuteAsync(string senderPhone, string messageBody, DateTime receivedAtUtc);

    /// <summary>
    /// Routes an inbound spreadsheet document for tenant-scoped bulk product onboarding (PRD Use Case 3).
    /// </summary>
    Task RouteAndExecuteDocumentAsync(string fromNumber, string mediaId, int tenantId, DateTime timestamp);
}
