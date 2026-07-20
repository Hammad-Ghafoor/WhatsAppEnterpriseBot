namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// Outbound Meta WhatsApp Cloud API client (Graph API /messages endpoint).
/// </summary>
public interface IWhatsAppGraphApiClient
{
    /// <summary>
    /// Sends a plain-text WhatsApp message to the given E.164 recipient.
    /// </summary>
    /// <returns><c>true</c> when Meta accepts the message; otherwise <c>false</c>.</returns>
    Task<bool> SendMessageAsync(string to, string messageBody, CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads media bytes for a Meta WhatsApp media identifier.
    /// </summary>
    Task<Stream> DownloadMediaStreamAsync(string mediaId, CancellationToken cancellationToken = default);
}
