using System.Text.Json.Serialization;

namespace WhatsAppEnterpriseBot.Models.Webhooks;

/// <summary>
/// Root payload for Meta WhatsApp Business Cloud API webhooks.
/// </summary>
public class MetaWebhookPayload
{
    [JsonPropertyName("object")]
    public string? ObjectType { get; set; }

    [JsonPropertyName("entry")]
    public List<MetaWebhookEntry>? Entry { get; set; }
}

public class MetaWebhookEntry
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("changes")]
    public List<MetaWebhookChange>? Changes { get; set; }
}

public class MetaWebhookChange
{
    [JsonPropertyName("field")]
    public string? Field { get; set; }

    [JsonPropertyName("value")]
    public MetaWebhookValue? Value { get; set; }
}

public class MetaWebhookValue
{
    [JsonPropertyName("messaging_product")]
    public string? MessagingProduct { get; set; }

    [JsonPropertyName("messages")]
    public List<MetaWebhookMessage>? Messages { get; set; }
}

public class MetaWebhookMessage
{
    [JsonPropertyName("from")]
    public string? From { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("timestamp")]
    public string? Timestamp { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("text")]
    public MetaWebhookText? Text { get; set; }

    [JsonPropertyName("document")]
    public MetaWebhookDocument? Document { get; set; }
}

public class MetaWebhookDocument
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("mime_type")]
    public string? MimeType { get; set; }

    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }
}

public class MetaWebhookText
{
    [JsonPropertyName("body")]
    public string? Body { get; set; }
}
