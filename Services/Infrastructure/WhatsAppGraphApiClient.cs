using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// HttpClient-backed Meta Graph API sender for POST /{phone-number-id}/messages.
/// Transient HTTP faults are retried by the Polly policy configured in Program.cs.
/// </summary>
public sealed class WhatsAppGraphApiClient : IWhatsAppGraphApiClient
{
    private readonly HttpClient _httpClient;
    private readonly WhatsAppAppSettings _settings;
    private readonly ILogger<WhatsAppGraphApiClient> _logger;

    public WhatsAppGraphApiClient(
        HttpClient httpClient,
        IOptions<WhatsAppAppSettings> settings,
        ILogger<WhatsAppGraphApiClient> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<bool> SendMessageAsync(string to, string messageBody, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.AccessToken) || string.IsNullOrWhiteSpace(_settings.PhoneNumberId))
        {
            _logger.LogError("WhatsAppApp AccessToken or PhoneNumberId is not configured.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(to) || string.IsNullOrWhiteSpace(messageBody))
        {
            _logger.LogWarning("Cannot send WhatsApp message: recipient or body is empty.");
            return false;
        }

        var recipient = to.Trim().TrimStart('+');
        var payload = new GraphTextMessageRequest
        {
            To = recipient,
            Text = new GraphTextBody { Body = messageBody }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_settings.PhoneNumberId}/messages")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error while calling Meta Graph API for recipient {Recipient}.", recipient);
            throw;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Meta Graph API request timed out for recipient {Recipient}.", recipient);
            throw;
        }

        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation("WhatsApp message accepted by Meta for recipient {Recipient}.", recipient);
            return true;
        }

        var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
        _logger.LogWarning(
            "Meta Graph API rejected message to {Recipient}. Status: {StatusCode}. Body: {ErrorBody}",
            recipient,
            (int)response.StatusCode,
            errorBody);

        if (IsTransientStatusCode(response.StatusCode))
        {
            throw new HttpRequestException(
                $"Meta Graph API transient failure {(int)response.StatusCode}: {errorBody}");
        }

        return false;
    }

    public async Task<Stream> DownloadMediaStreamAsync(string mediaId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.AccessToken))
        {
            throw new InvalidOperationException("WhatsAppApp AccessToken is not configured.");
        }

        if (string.IsNullOrWhiteSpace(mediaId))
        {
            throw new ArgumentException("Media ID is required.", nameof(mediaId));
        }

        using var metadataRequest = new HttpRequestMessage(HttpMethod.Get, mediaId);
        metadataRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);

        HttpResponseMessage metadataResponse;
        try
        {
            metadataResponse = await _httpClient.SendAsync(metadataRequest, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error while fetching media metadata for {MediaId}.", mediaId);
            throw;
        }

        if (!metadataResponse.IsSuccessStatusCode)
        {
            var errorBody = await metadataResponse.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning(
                "Meta Graph API rejected media metadata request for {MediaId}. Status: {StatusCode}. Body: {ErrorBody}",
                mediaId,
                (int)metadataResponse.StatusCode,
                errorBody);

            if (IsTransientStatusCode(metadataResponse.StatusCode))
            {
                throw new HttpRequestException(
                    $"Meta Graph API transient media metadata failure {(int)metadataResponse.StatusCode}: {errorBody}");
            }

            metadataResponse.EnsureSuccessStatusCode();
        }

        var metadata = await metadataResponse.Content.ReadFromJsonAsync<MediaMetadataResponse>(cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException($"Media metadata for {mediaId} could not be parsed.");

        if (string.IsNullOrWhiteSpace(metadata.Url))
        {
            throw new InvalidOperationException($"Media metadata for {mediaId} did not include a download URL.");
        }

        using var downloadRequest = new HttpRequestMessage(HttpMethod.Get, metadata.Url);
        downloadRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);

        HttpResponseMessage downloadResponse;
        try
        {
            downloadResponse = await _httpClient.SendAsync(
                downloadRequest,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error while downloading media file for {MediaId}.", mediaId);
            throw;
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Meta media download timed out for {MediaId}.", mediaId);
            throw;
        }

        if (!downloadResponse.IsSuccessStatusCode)
        {
            var errorBody = await downloadResponse.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning(
                "Meta media download failed for {MediaId}. Status: {StatusCode}. Body: {ErrorBody}",
                mediaId,
                (int)downloadResponse.StatusCode,
                errorBody);

            if (IsTransientStatusCode(downloadResponse.StatusCode))
            {
                throw new HttpRequestException(
                    $"Meta Graph API transient media download failure {(int)downloadResponse.StatusCode}: {errorBody}");
            }

            downloadResponse.EnsureSuccessStatusCode();
        }

        await using var networkStream = await downloadResponse.Content.ReadAsStreamAsync(cancellationToken);
        var memoryStream = new MemoryStream();
        await networkStream.CopyToAsync(memoryStream, cancellationToken);
        memoryStream.Position = 0;

        _logger.LogInformation(
            "Downloaded media {MediaId} ({MimeType}, {FileSize} bytes).",
            mediaId,
            metadata.MimeType ?? "unknown",
            memoryStream.Length);

        return memoryStream;
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests
            or >= HttpStatusCode.InternalServerError;

    private sealed class GraphTextMessageRequest
    {
        [JsonPropertyName("messaging_product")]
        public string MessagingProduct { get; init; } = "whatsapp";

        [JsonPropertyName("recipient_type")]
        public string RecipientType { get; init; } = "individual";

        [JsonPropertyName("to")]
        public required string To { get; init; }

        [JsonPropertyName("type")]
        public string Type { get; init; } = "text";

        [JsonPropertyName("text")]
        public required GraphTextBody Text { get; init; }
    }

    private sealed class GraphTextBody
    {
        [JsonPropertyName("preview_url")]
        public bool PreviewUrl { get; init; }

        [JsonPropertyName("body")]
        public required string Body { get; init; }
    }

    private sealed class MediaMetadataResponse
    {
        [JsonPropertyName("url")]
        public string? Url { get; init; }

        [JsonPropertyName("mime_type")]
        public string? MimeType { get; init; }

        [JsonPropertyName("file_size")]
        public long? FileSize { get; init; }
    }
}
