using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Hawli.UserService.Payouts;

public interface IHmacSignatureVerifier
{
    bool Verify(string rawPayload, string? signatureHeader);
    string ComputeSignature(string rawPayload);
}

public sealed class HmacSignatureVerifier : IHmacSignatureVerifier
{
    private readonly PayoutOptions _options;

    public HmacSignatureVerifier(IOptions<PayoutOptions> options)
    {
        _options = options.Value;
    }

    public bool Verify(string rawPayload, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        var expected = ComputeSignature(rawPayload);
        var provided = signatureHeader.Trim();

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(provided);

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
