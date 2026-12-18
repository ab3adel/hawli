using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hawli.DonatorService.Checkout;

public sealed class PaymentGatewayOptions
{
    public const string SectionName = "PaymentGateway";

    public string BaseUrl { get; set; } = "https://api.stripe.com";
    public string CheckoutBaseUrl { get; set; } = "https://checkout.stripe.com/c/pay";
    public string SecretKey { get; set; } = string.Empty;
    public string PublishableKey { get; set; } = string.Empty;
    public string SuccessUrl { get; set; } = "http://localhost:4200/checkout/success";
    public string CancelUrl { get; set; } = "http://localhost:4200/checkout/cancel";
    public bool UseSimulation { get; set; } = true;
    public bool UseDirectPayoutDestination { get; set; } = false;
}

public sealed record DirectPayoutSessionResult(
    string GatewayPaymentId,
    string CheckoutUrl,
    string ClientSecret);

public interface IPaymentCheckoutClient
{
    Task<DirectPayoutSessionResult> CreateDirectPayoutSessionAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string destinationPayoutAccountId,
        CancellationToken cancellationToken = default);
}

public sealed class SimulatedPaymentCheckoutClient : IPaymentCheckoutClient
{
    private readonly PaymentGatewayOptions _options;

    public SimulatedPaymentCheckoutClient(IOptions<PaymentGatewayOptions> options)
    {
        _options = options.Value;
    }

    public Task<DirectPayoutSessionResult> CreateDirectPayoutSessionAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string destinationPayoutAccountId,
        CancellationToken cancellationToken = default)
    {
        var paymentIntentId = $"pi_{donationId:N}"[..24];
        var clientSecret = $"{paymentIntentId}_secret_{Guid.NewGuid():N}"[..40];
        var checkoutUrl =
            $"{_options.CheckoutBaseUrl}/{paymentIntentId}?destination={Uri.EscapeDataString(destinationPayoutAccountId)}&amount={amount}&currency={currency}";

        return Task.FromResult(new DirectPayoutSessionResult(paymentIntentId, checkoutUrl, clientSecret));
    }
}

public sealed class StripePaymentCheckoutClient : IPaymentCheckoutClient
{
    private static readonly HashSet<string> ZeroDecimalCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "BIF", "CLP", "DJF", "GNF", "JPY", "KMF", "KRW", "MGA", "PYG",
        "RWF", "UGX", "VND", "VUV", "XAF", "XOF", "XPF"
    };

    private readonly HttpClient _httpClient;
    private readonly PaymentGatewayOptions _options;
    private readonly SimulatedPaymentCheckoutClient _simulatedFallback;

    public StripePaymentCheckoutClient(HttpClient httpClient, IOptions<PaymentGatewayOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _simulatedFallback = new SimulatedPaymentCheckoutClient(options);
    }

    public async Task<DirectPayoutSessionResult> CreateDirectPayoutSessionAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string destinationPayoutAccountId,
        CancellationToken cancellationToken = default)
    {
        if (_options.UseSimulation || string.IsNullOrWhiteSpace(_options.SecretKey))
        {
            return await _simulatedFallback.CreateDirectPayoutSessionAsync(
                donationId,
                postId,
                amount,
                currency,
                destinationPayoutAccountId,
                cancellationToken);
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "usd" : currency.Trim().ToLowerInvariant();
        var unitAmount = ZeroDecimalCurrencies.Contains(normalizedCurrency)
            ? (long)Math.Round(amount, MidpointRounding.AwayFromZero)
            : (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        var successUrl = AppendQueryParam(_options.SuccessUrl, "postId", postId.ToString("D"));
        if (!successUrl.Contains("{CHECKOUT_SESSION_ID}", StringComparison.Ordinal))
        {
            successUrl = AppendQueryParam(successUrl, "session_id", "{CHECKOUT_SESSION_ID}", encodeValue: false);
        }

        var cancelUrl = AppendQueryParam(_options.CancelUrl, "postId", postId.ToString("D"));

        var formFields = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", successUrl),
            new("cancel_url", cancelUrl),
            new("client_reference_id", donationId.ToString("D")),
            new("line_items[0][quantity]", "1"),
            new("line_items[0][price_data][currency]", normalizedCurrency),
            new("line_items[0][price_data][unit_amount]", unitAmount.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("line_items[0][price_data][product_data][name]", "Hawli Campaign Donation"),
            new("metadata[donation_id]", donationId.ToString("D")),
            new("metadata[post_id]", postId.ToString("D")),
            new("payment_intent_data[metadata][donation_id]", donationId.ToString("D")),
            new("payment_intent_data[metadata][post_id]", postId.ToString("D"))
        };

        if (!string.IsNullOrWhiteSpace(destinationPayoutAccountId))
        {
            formFields.Add(new("metadata[destination_payout_account_id]", destinationPayoutAccountId));

            if (_options.UseDirectPayoutDestination)
            {
                formFields.Add(new("payment_intent_data[transfer_data][destination]", destinationPayoutAccountId));
            }
        }

        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/checkout/sessions")
        {
            Content = new FormUrlEncodedContent(formFields)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.SecretKey.Trim());
        request.Headers.Add("Idempotency-Key", donationId.ToString("D"));

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var stripeError = TryExtractStripeError(responseJson) ?? $"Stripe API returned HTTP {(int)response.StatusCode}.";
            throw new InvalidOperationException($"Stripe checkout session creation failed: {stripeError}");
        }

        using var doc = JsonDocument.Parse(responseJson);
        var root = doc.RootElement;
        var sessionId = root.GetProperty("id").GetString()
                        ?? throw new InvalidOperationException("Stripe Checkout Session response missing id.");
        var checkoutUrl = root.GetProperty("url").GetString()
                          ?? throw new InvalidOperationException("Stripe Checkout Session response missing url.");
        var clientSecret = root.TryGetProperty("client_secret", out var cs) && cs.ValueKind == JsonValueKind.String
            ? cs.GetString() ?? $"{sessionId}_stripe"
            : $"{sessionId}_stripe";

        return new DirectPayoutSessionResult(sessionId, checkoutUrl, clientSecret);
    }

    private static string? TryExtractStripeError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string AppendQueryParam(string url, string key, string value, bool encodeValue = true)
    {
        var separator = url.Contains('?') ? "&" : "?";
        var formattedValue = encodeValue ? Uri.EscapeDataString(value) : value;
        return $"{url}{separator}{Uri.EscapeDataString(key)}={formattedValue}";
    }
}
