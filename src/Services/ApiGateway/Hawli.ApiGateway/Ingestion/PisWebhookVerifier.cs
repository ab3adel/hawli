using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Hawli.ApiGateway.Ingestion;

public sealed class PisWebhookOptions
{
    public const string SectionName = "PisWebhook";

    public string WebhookSecret { get; set; } = "hawli-dev-pis-webhook-secret";
    public string SignatureHeaderName { get; set; } = "X-Pis-Signature";
}

public interface IPisWebhookVerifier
{
    bool Verify(string rawPayload, IHeaderDictionary headers);
    string ComputeSignature(string rawPayload);
}

public sealed class PisWebhookVerifier : IPisWebhookVerifier
{
    private readonly PisWebhookOptions _options;

    public PisWebhookVerifier(IOptions<PisWebhookOptions> options)
    {
        _options = options.Value;
    }

    public bool Verify(string rawPayload, IHeaderDictionary headers)
    {
        var signature = headers[_options.SignatureHeaderName].FirstOrDefault()
                        ?? headers["Tl-Signature"].FirstOrDefault()
                        ?? headers["X-Webhook-Signature"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var expected = ComputeSignature(rawPayload);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(signature.Trim());

        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }

    public string ComputeSignature(string rawPayload)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_options.WebhookSecret);
        var payloadBytes = Encoding.UTF8.GetBytes(rawPayload);
        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
