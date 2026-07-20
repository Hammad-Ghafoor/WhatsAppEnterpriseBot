using Hangfire;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppEnterpriseBot.Data;
using WhatsAppEnterpriseBot.Models.Webhooks;
using WhatsAppEnterpriseBot.Services.Background;

namespace WhatsAppEnterpriseBot.Controllers;

/// <summary>
/// High-performance Meta webhook ingress — enqueues work and returns immediately (PRD Sections 3 &amp; 5).
/// </summary>
[ApiController]
[Route("api/v1/whatsapp")]
public class HighPerformanceWebhookController : ControllerBase
{
    private const string ExcelOpenXmlMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string CsvMimeType = "text/csv";

    private readonly IBackgroundJobClient _queueClient;
    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<HighPerformanceWebhookController> _logger;

    public HighPerformanceWebhookController(
        IBackgroundJobClient queueClient,
        AppDbContext db,
        IConfiguration configuration,
        ILogger<HighPerformanceWebhookController> logger)
    {
        _queueClient = queueClient;
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// Meta webhook verification handshake — echoes hub.challenge when verify token matches.
    /// </summary>
    [HttpGet("webhook")]
    [Produces("text/plain")]
    public IActionResult VerifyWebhook(
        [FromQuery(Name = "hub.mode")] string? hubMode,
        [FromQuery(Name = "hub.verify_token")] string? hubVerifyToken,
        [FromQuery(Name = "hub.challenge")] string? hubChallenge)
    {
        var expectedToken = _configuration["WhatsApp:VerifyToken"];

        if (hubMode == "subscribe"
            && !string.IsNullOrEmpty(expectedToken)
            && hubVerifyToken == expectedToken
            && !string.IsNullOrEmpty(hubChallenge))
        {
            _logger.LogInformation("Meta webhook verification succeeded.");
            return Content(hubChallenge, "text/plain");
        }

        _logger.LogWarning("Meta webhook verification failed for mode {HubMode}.", hubMode);
        return Unauthorized();
    }

    /// <summary>
    /// Accepts inbound chat payloads, enqueues background processing, and responds within milliseconds.
    /// </summary>
    [HttpPost("webhook")]
    public async Task<IActionResult> IngestIncomingMessage([FromBody] MetaWebhookPayload? payload)
    {
        if (payload is null)
        {
            return BadRequest();
        }

        var rawMessage = payload.Entry?
            .FirstOrDefault()?
            .Changes?
            .FirstOrDefault()?
            .Value?
            .Messages?
            .FirstOrDefault();

        if (rawMessage is null || string.IsNullOrWhiteSpace(rawMessage.From))
        {
            return Ok();
        }

        if (rawMessage.Document is not null
            && !string.IsNullOrWhiteSpace(rawMessage.Document.Id)
            && IsSupportedSpreadsheetMimeType(rawMessage.Document.MimeType))
        {
            var sanitizedPhone = rawMessage.From.Replace("+", string.Empty).Trim();

            var tenant = await _db.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.OwnerWhatsApp == sanitizedPhone);

            if (tenant is not null)
            {
                _logger.LogInformation(
                    "Spreadsheet document from tenant {TenantId}. Enqueueing bulk onboarding for media {MediaId}.",
                    tenant.TenantId,
                    rawMessage.Document.Id);

                _queueClient.Enqueue<IWhatsAppMessageProcessor>(processor =>
                    processor.RouteAndExecuteDocumentAsync(
                        rawMessage.From,
                        rawMessage.Document.Id,
                        tenant.TenantId,
                        DateTime.UtcNow));
            }
            else
            {
                _logger.LogWarning(
                    "Spreadsheet document ignored: no tenant registered for phone {SanitizedPhone}.",
                    sanitizedPhone);
            }

            return Ok();
        }

        var messageBody = rawMessage.Text?.Body;
        if (string.IsNullOrWhiteSpace(messageBody))
        {
            return Ok();
        }

        _queueClient.Enqueue<IWhatsAppMessageProcessor>(processor =>
            processor.RouteAndExecuteAsync(rawMessage.From, messageBody, DateTime.UtcNow));

        return Ok();
    }

    private static bool IsSupportedSpreadsheetMimeType(string? mimeType) =>
        string.Equals(mimeType, ExcelOpenXmlMimeType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(mimeType, CsvMimeType, StringComparison.OrdinalIgnoreCase);
}
