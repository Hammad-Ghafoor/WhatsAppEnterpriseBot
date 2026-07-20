namespace WhatsAppEnterpriseBot.Services.Infrastructure;

public sealed class WhatsAppAppSettings
{
    public const string SectionName = "WhatsAppApp";

    public string AccessToken { get; set; } = string.Empty;

    public string PhoneNumberId { get; set; } = string.Empty;

    /// <summary>
    /// Meta Graph API version segment (e.g. v19.0).
    /// </summary>
    public string ApiVersion { get; set; } = "v19.0";
}
