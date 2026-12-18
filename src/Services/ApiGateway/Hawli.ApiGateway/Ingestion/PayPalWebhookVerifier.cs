using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hawli.ApiGateway.Ingestion;

public sealed class PayPalWebhookOptions
{
    public const string SectionName = "PayPalWebhook";

    public string WebhookSecret { get; set; } = "hawli-dev-paypal-webhook-secret";
    public string SignatureHeaderName { get; set; } = "PAYPAL-TRANSMISSION-SIG";
    public string BaseUrl { get; set; } = "https://api-m.sandbox.paypal.com";
    public string WebhookId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public bool UseSimulation { get; set; } = true;
}

public interface IPayPalWebhookVerifier
{
    Task<bool> VerifyAsync(string rawPayload, IHeaderDictionary headers, CancellationToken cancellationToken = default);
    string ComputeSignature(string rawPayload);
}

public sealed class PayPalWebhookVerifier : IPayPalWebhookVerifier
{
    private readonly HttpClient _httpClient;
    private readonly PayPalWebhookOptions _options;

    public PayPalWebhookVerifier(HttpClient httpClient, IOptions<PayPalWebhookOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<bool> VerifyAsync(string rawPayload, IHeaderDictionary headers, CancellationToken cancellationToken = default)
    {
        var signature = headers[_options.SignatureHeaderName].FirstOrDefault()
                        ?? headers["X-Webhook-Signature"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        if (_options.UseSimulation ||
            string.IsNullOrWhiteSpace(_options.WebhookId) ||
            string.IsNullOrWhiteSpace(_options.ClientId) ||
            string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            var expected = ComputeSignature(rawPayload);
            var expectedBytes = Encoding.UTF8.GetBytes(expected);
            var providedBytes = Encoding.UTF8.GetBytes(signature.Trim());

            return expectedBytes.Length == providedBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
        }

        var transmissionId = headers["PAYPAL-TRANSMISSION-ID"].FirstOrDefault();
        var transmissionTime = headers["PAYPAL-TRANSMISSION-TIME"].FirstOrDefault();
        var certUrl = headers["PAYPAL-CERT-URL"].FirstOrDefault();
        var authAlgo = headers["PAYPAL-AUTH-ALGO"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(transmissionId) ||
            string.IsNullOrWhiteSpace(transmissionTime) ||
            string.IsNullOrWhiteSpace(certUrl) ||
            string.IsNullOrWhiteSpace(authAlgo))
        {
            return false;
        }

        var token = await GetAccessTokenAsync(cancellationToken);
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var eventDoc = JsonDocument.Parse(rawPayload);

        var verifyBody = JsonSerializer.Serialize(new
        {
            auth_algo = authAlgo,
            cert_url = certUrl,
            transmission_id = transmissionId,
            transmission_sig = signature,
            transmission_time = transmissionTime,
            webhook_id = _options.WebhookId,
            webhook_event = eventDoc.RootElement
        });

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/notifications/verify-webhook-signature")
        {
            Content = new StringContent(verifyBody, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var res = await _httpClient.SendAsync(req, cancellationToken);
        if (!res.IsSuccessStatusCode)
        {
            return false;
        }

        var resJson = await res.Content.ReadAsStringAsync(cancellationToken);
        using var resDoc = JsonDocument.Parse(resJson);
        return resDoc.RootElement.TryGetProperty("verification_status", out var status) &&
               string.Equals(status.GetString(), "SUCCESS", StringComparison.OrdinalIgnoreCase);
    }

    public string ComputeSignature(string rawPayload)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_options.WebhookSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(rawPayload);
        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")])
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        using var res = await _httpClient.SendAsync(req, cancellationToken);
        res.EnsureSuccessStatusCode();

        var json = await res.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("access_token").GetString()
               ?? throw new InvalidOperationException("PayPal OAuth response missing access_token.");
    }
}
