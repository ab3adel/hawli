using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Hawli.ApiGateway.Ingestion;

public sealed class PaymentWebhookOptions
{
    public const string SectionName = "PaymentWebhook";

    public string WebhookSecret { get; set; } = "hawli-dev-payment-webhook-secret";
    public string StripeWebhookSecret { get; set; } = string.Empty;
    public string SignatureHeaderName { get; set; } = "X-Webhook-Signature";
    public int ToleranceSeconds { get; set; } = 300;
}

public interface IPaymentWebhookSignatureVerifier
{
    bool Verify(string rawPayload, string? signatureHeader);
    string ComputeSignature(string rawPayload);
    string ComputeStripeSignature(string rawPayload, long unixTimestamp);
}

public sealed class PaymentWebhookSignatureVerifier : IPaymentWebhookSignatureVerifier
{
    private readonly PaymentWebhookOptions _options;

    public PaymentWebhookSignatureVerifier(IOptions<PaymentWebhookOptions> options)
    {
        _options = options.Value;
    }

    public bool Verify(string rawPayload, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var provided = signatureHeader.Trim();
        if (provided.Contains("t=", StringComparison.Ordinal) && provided.Contains("v1=", StringComparison.Ordinal))
        {
            return VerifyStripeSignature(rawPayload, provided);
        }

        var expected = ComputeSignature(rawPayload);
        return FixedTimeEqualsUtf8(expected, provided);
    }

    public string ComputeSignature(string rawPayload) =>
        ComputeHmacHex(_options.WebhookSecret, rawPayload);

    public string ComputeStripeSignature(string rawPayload, long unixTimestamp)
    {
        var secret = GetStripeSecret();
        var signedPayload = $"{unixTimestamp}.{rawPayload}";
        var sig = ComputeHmacHex(secret, signedPayload);
        return $"t={unixTimestamp},v1={sig}";
    }

    private bool VerifyStripeSignature(string rawPayload, string header)
    {
        long? timestamp = null;
        var v1Signatures = new List<string>();

        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = part.IndexOf('=');
            if (idx <= 0 || idx == part.Length - 1)
            {
                continue;
            }

            var key = part[..idx].Trim();
            var value = part[(idx + 1)..].Trim();

            if (key == "t" && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedTs))
            {
                timestamp = parsedTs;
            }
            else if (key == "v1")
            {
                v1Signatures.Add(value.ToLowerInvariant());
            }
        }

        if (!timestamp.HasValue || v1Signatures.Count == 0)
        {
            return false;
        }

        if (_options.ToleranceSeconds > 0)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (Math.Abs(now - timestamp.Value) > _options.ToleranceSeconds)
            {
                return false;
            }
        }

        var expected = ComputeHmacHex(GetStripeSecret(), $"{timestamp.Value}.{rawPayload}");
        foreach (var candidate in v1Signatures)
        {
            if (FixedTimeEqualsUtf8(expected, candidate))
            {
                return true;
            }
        }

        return false;
    }

    private string GetStripeSecret() =>
        string.IsNullOrWhiteSpace(_options.StripeWebhookSecret)
            ? _options.WebhookSecret
            : _options.StripeWebhookSecret.Trim();

    private static string ComputeHmacHex(string secret, string payload)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool FixedTimeEqualsUtf8(string expected, string provided)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        return expectedBytes.Length == providedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
    }
}
