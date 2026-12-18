using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hawli.DonatorService.Checkout;

public sealed class PisOptions
{
    public const string SectionName = "OpenBankingPis";

    public string BaseUrl { get; set; } = "https://api.truelayer-sandbox.com";
    public string AuthorizationBaseUrl { get; set; } = "https://pay.truelayer-sandbox.com";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = "http://localhost:4200/checkout/success";
    public bool UseSimulation { get; set; } = true;
    public bool UseStripe { get; set; } = false;
}

public interface IPisInitiationClient
{
    Task<DirectPayoutSessionResult> CreatePaymentInitiationAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string beneficiaryIban,
        string beneficiaryName,
        CancellationToken cancellationToken = default);
}

public sealed class PisInitiationClient : IPisInitiationClient
{
    private static readonly HashSet<string> ZeroDecimalCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "BIF", "CLP", "DJF", "GNF", "JPY", "KMF", "KRW", "MGA", "PYG",
        "RWF", "UGX", "VND", "VUV", "XAF", "XOF", "XPF"
    };

    private readonly HttpClient _httpClient;
    private readonly PisOptions _options;
    private readonly PaymentGatewayOptions _stripeOptions;

    public PisInitiationClient(
        HttpClient httpClient,
        IOptions<PisOptions> options,
        IOptions<PaymentGatewayOptions>? stripeOptions = null)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _stripeOptions = stripeOptions?.Value ?? new PaymentGatewayOptions();
    }

    public async Task<DirectPayoutSessionResult> CreatePaymentInitiationAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string beneficiaryIban,
        string beneficiaryName,
        CancellationToken cancellationToken = default)
    {
        var normalizedIban = (beneficiaryIban ?? string.Empty).Replace(" ", "").Trim().ToUpperInvariant();
        var remittanceRef = $"HWL-{donationId:N}"[..16];

        if (_options.UseStripe &&
            !_stripeOptions.UseSimulation &&
            !string.IsNullOrWhiteSpace(_stripeOptions.SecretKey))
        {
            return await CreateStripeBankTransferSessionAsync(
                donationId,
                postId,
                amount,
                currency,
                normalizedIban,
                beneficiaryName,
                remittanceRef,
                cancellationToken);
        }

        if (_options.UseSimulation ||
            string.IsNullOrWhiteSpace(_options.ClientId) ||
            string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            var simulatedPaymentId = $"pis_pay_{donationId:N}"[..24];
            var formattedAmount = amount.ToString("F2", CultureInfo.InvariantCulture);
            var checkoutUrl =
                $"{_options.AuthorizationBaseUrl}?payment_id={simulatedPaymentId}&iban={Uri.EscapeDataString(normalizedIban)}&amount={formattedAmount}&currency={Uri.EscapeDataString(currency)}&reference={remittanceRef}";

            return new DirectPayoutSessionResult(simulatedPaymentId, checkoutUrl, $"{simulatedPaymentId}_pis");
        }

        var accessToken = await GetAccessTokenAsync(cancellationToken);
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var amountInMinor = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        var payload = new
        {
            amount_in_minor = amountInMinor,
            currency = currency.ToUpperInvariant(),
            payment_method = new
            {
                type = "bank_transfer",
                provider_selection = new { type = "user_selected" },
                beneficiary = new
                {
                    type = "external_account",
                    account_holder_name = beneficiaryName,
                    reference = remittanceRef,
                    account_identifier = new
                    {
                        type = "iban",
                        iban = normalizedIban
                    }
                }
            },
            metadata = new
            {
                donation_id = donationId.ToString("D"),
                post_id = postId.ToString("D")
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v3/payments")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Add("Idempotency-Key", donationId.ToString("D"));

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var paymentId = root.GetProperty("id").GetString()
                        ?? throw new InvalidOperationException("PIS payment response missing id.");
        var resourceToken = root.TryGetProperty("resource_token", out var rt) ? rt.GetString() : string.Empty;

        var authUrl =
            $"{_options.AuthorizationBaseUrl.TrimEnd('/')}/payments#payment_id={Uri.EscapeDataString(paymentId)}&resource_token={Uri.EscapeDataString(resourceToken ?? string.Empty)}&return_uri={Uri.EscapeDataString(_options.RedirectUri)}";

        return new DirectPayoutSessionResult(paymentId, authUrl, $"{paymentId}_pis");
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/connect/token")
        {
            Content = new FormUrlEncodedContent(
            [
                new KeyValuePair<string, string>("grant_type", "client_credentials"),
                new KeyValuePair<string, string>("client_id", _options.ClientId),
                new KeyValuePair<string, string>("client_secret", _options.ClientSecret),
                new KeyValuePair<string, string>("scope", "payments")
            ])
        };

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("access_token").GetString()
               ?? throw new InvalidOperationException("PIS OAuth response missing access_token.");
    }

    private async Task<DirectPayoutSessionResult> CreateStripeBankTransferSessionAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string normalizedIban,
        string beneficiaryName,
        string remittanceRef,
        CancellationToken cancellationToken)
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "usd" : currency.Trim().ToLowerInvariant();
        var unitAmount = ZeroDecimalCurrencies.Contains(normalizedCurrency)
            ? (long)Math.Round(amount, MidpointRounding.AwayFromZero)
            : (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);

        var preferredMethod = normalizedCurrency switch
        {
            "usd" => "us_bank_account",
            "eur" => "sepa_debit",
            "gbp" => "bacs_debit",
            _ => null
        };

        var response = await SendStripeSessionRequestAsync(
            donationId,
            postId,
            unitAmount,
            normalizedCurrency,
            normalizedIban,
            beneficiaryName,
            remittanceRef,
            preferredMethod,
            cancellationToken);

        // If the specific bank payment method type isn't activated on the Stripe account yet,
        // retry using Stripe's dynamic payment methods configured in the Stripe Dashboard.
        if (!response.Succeeded && preferredMethod is not null && response.StatusCode == 400)
        {
            response = await SendStripeSessionRequestAsync(
                donationId,
                postId,
                unitAmount,
                normalizedCurrency,
                normalizedIban,
                beneficiaryName,
                remittanceRef,
                paymentMethodType: null,
                cancellationToken);
        }

        if (!response.Succeeded)
        {
            throw new InvalidOperationException($"Stripe bank transfer checkout creation failed: {response.ErrorMessage}");
        }

        return response.Result!;
    }

    private async Task<(bool Succeeded, int StatusCode, DirectPayoutSessionResult? Result, string? ErrorMessage)> SendStripeSessionRequestAsync(
        Guid donationId,
        Guid postId,
        long unitAmount,
        string normalizedCurrency,
        string normalizedIban,
        string beneficiaryName,
        string remittanceRef,
        string? paymentMethodType,
        CancellationToken cancellationToken)
    {
        var successUrl = AppendQueryParam(_stripeOptions.SuccessUrl, "postId", postId.ToString("D"));
        if (!successUrl.Contains("{CHECKOUT_SESSION_ID}", StringComparison.Ordinal))
        {
            successUrl = AppendQueryParam(successUrl, "session_id", "{CHECKOUT_SESSION_ID}", encodeValue: false);
        }
        var cancelUrl = AppendQueryParam(_stripeOptions.CancelUrl, "postId", postId.ToString("D"));

        var formFields = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", successUrl),
            new("cancel_url", cancelUrl),
            new("client_reference_id", donationId.ToString("D")),
            new("line_items[0][quantity]", "1"),
            new("line_items[0][price_data][currency]", normalizedCurrency),
            new("line_items[0][price_data][unit_amount]", unitAmount.ToString(CultureInfo.InvariantCulture)),
            new("line_items[0][price_data][product_data][name]", "Hawli Bank Transfer Donation"),
            new("metadata[donation_id]", donationId.ToString("D")),
            new("metadata[post_id]", postId.ToString("D")),
            new("metadata[payment_method]", PaymentMethods.BankTransferPis),
            new("metadata[remittance_reference]", remittanceRef),
            new("payment_intent_data[metadata][donation_id]", donationId.ToString("D")),
            new("payment_intent_data[metadata][post_id]", postId.ToString("D"))
        };

        if (!string.IsNullOrWhiteSpace(normalizedIban))
        {
            formFields.Add(new("metadata[beneficiary_iban]", normalizedIban));
        }
        if (!string.IsNullOrWhiteSpace(beneficiaryName))
        {
            formFields.Add(new("metadata[beneficiary_name]", beneficiaryName));
        }
        if (!string.IsNullOrWhiteSpace(paymentMethodType))
        {
            formFields.Add(new("payment_method_types[0]", paymentMethodType));
        }

        var baseUrl = _stripeOptions.BaseUrl.TrimEnd('/');
        var idempotencyKey = paymentMethodType is null
            ? $"{donationId:D}-bank-fallback"
            : $"{donationId:D}-bank";

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/checkout/sessions")
        {
            Content = new FormUrlEncodedContent(formFields)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _stripeOptions.SecretKey.Trim());
        request.Headers.Add("Idempotency-Key", idempotencyKey);

        using var httpResponse = await _httpClient.SendAsync(request, cancellationToken);
        var json = await httpResponse.Content.ReadAsStringAsync(cancellationToken);

        if (!httpResponse.IsSuccessStatusCode)
        {
            string? message = null;
            try
            {
                using var errDoc = JsonDocument.Parse(json);
                if (errDoc.RootElement.TryGetProperty("error", out var err) &&
                    err.TryGetProperty("message", out var msg))
                {
                    message = msg.GetString();
                }
            }
            catch (JsonException)
            {
            }

            return (false, (int)httpResponse.StatusCode, null, message ?? $"Stripe API returned HTTP {(int)httpResponse.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var sessionId = root.GetProperty("id").GetString()
                        ?? throw new InvalidOperationException("Stripe Checkout Session response missing id.");
        var checkoutUrl = root.GetProperty("url").GetString()
                          ?? throw new InvalidOperationException("Stripe Checkout Session response missing url.");
        var clientSecret = root.TryGetProperty("client_secret", out var cs) && cs.ValueKind == JsonValueKind.String
            ? cs.GetString() ?? $"{sessionId}_stripe_bank"
            : $"{sessionId}_stripe_bank";

        return (true, (int)httpResponse.StatusCode, new DirectPayoutSessionResult(sessionId, checkoutUrl, clientSecret), null);
    }

    private static string AppendQueryParam(string url, string key, string value, bool encodeValue = true)
    {
        var separator = url.Contains('?') ? "&" : "?";
        var formattedValue = encodeValue ? Uri.EscapeDataString(value) : value;
        return $"{url}{separator}{Uri.EscapeDataString(key)}={formattedValue}";
    }
}
