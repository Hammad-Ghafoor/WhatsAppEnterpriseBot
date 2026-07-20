using System.Net;
using Polly;
using Polly.Extensions.Http;

namespace WhatsAppEnterpriseBot.Services.Infrastructure;

/// <summary>
/// Polly resilience policies for outbound Meta Graph API HTTP calls.
/// </summary>
internal static class MetaGraphApiResiliencePolicies
{
    private const int MaxRetryAttempts = 3;

    public static IAsyncPolicy<HttpResponseMessage> CreateRetryPolicy() =>
        HttpPolicyExtensions
            .HandleTransientHttpError()
            .OrResult(response => response.StatusCode == HttpStatusCode.TooManyRequests)
            .WaitAndRetryAsync(
                MaxRetryAttempts,
                retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));
}
