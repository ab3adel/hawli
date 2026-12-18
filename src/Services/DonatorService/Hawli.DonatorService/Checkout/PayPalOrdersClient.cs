using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Hawli.DonatorService.Checkout;

public sealed class PayPalOptions
{
    public const string SectionName = "PayPal";

    public string BaseUrl { get; set; } = "https://api-m.sandbox.paypal.com";
    public string CheckoutBaseUrl { get; set; } = "https://www.sandbox.paypal.com/checkoutnow";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string ReturnUrl { get; set; } = "http://localhost:4200/checkout/success";
    public string CancelUrl { get; set; } = "http://localhost:4200/checkout/cancel";
    public bool UseSimulation { get; set; } = true;
}

public interface IPayPalOrdersClient
{
    Task<DirectPayoutSessionResult> CreateOrderAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string? payeeReference,
        CancellationToken cancellationToken = default);

    Task<bool> CaptureOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default);
}

public sealed class PayPalOrdersClient : IPayPalOrdersClient
{
    private readonly HttpClient _httpClient;
    private readonly PayPalOptions _options;

    public PayPalOrdersClient(HttpClient httpClient, IOptions<PayPalOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<DirectPayoutSessionResult> CreateOrderAsync(
        Guid donationId,
        Guid postId,
        decimal amount,
        string currency,
        string? payeeReference,
        CancellationToken cancellationToken = default)
    {
        if (_options.UseSimulation ||
            string.IsNullOrWhiteSpace(_options.ClientId) ||
            string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            var simulatedOrderId = $"pp_ord_{donationId:N}"[..24];
            var formattedAmount = amount.ToString("F2", CultureInfo.InvariantCulture);
            var checkoutUrl =
                $"{_options.CheckoutBaseUrl}?token={simulatedOrderId}&amount={formattedAmount}&currency={Uri.EscapeDataString(currency)}&custom_id={donationId:D}";

            return new DirectPayoutSessionResult(simulatedOrderId, checkoutUrl, $"{simulatedOrderId}_paypal");
        }

        var accessToken = await GetAccessTokenAsync(cancellationToken);
        var baseUrl = _options.BaseUrl.TrimEnd('/');

        var purchaseUnit = new Dictionary<string, object>
        {
            ["reference_id"] = postId.ToString("D"),
            ["custom_id"] = donationId.ToString("D"),
            ["amount"] = new
            {
                currency_code = currency.ToUpperInvariant(),
                value = amount.ToString("F2", CultureInfo.InvariantCulture)
            }
        };

        if (!string.IsNullOrWhiteSpace(payeeReference) && payeeReference.Contains('@'))
        {
            purchaseUnit["payee"] = new { email_address = payeeReference.Trim() };
        }

        var returnUrl = AppendQueryParam(_options.ReturnUrl, "postId", postId.ToString("D"));
        var cancelUrl = AppendQueryParam(_options.CancelUrl, "postId", postId.ToString("D"));

        var orderPayload = new
        {
            intent = "CAPTURE",
            purchase_units = new[] { purchaseUnit },
            application_context = new
            {
                return_url = returnUrl,
                cancel_url = cancelUrl
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v2/checkout/orders")
        {
            Content = new StringContent(JsonSerializer.Serialize(orderPayload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(responseJson);
        var root = doc.RootElement;
        var orderId = root.GetProperty("id").GetString()
                      ?? throw new InvalidOperationException("PayPal order response missing id.");

        string? approveUrl = null;
        if (root.TryGetProperty("links", out var links))
        {
            foreach (var link in links.EnumerateArray())
            {
                if (link.TryGetProperty("rel", out var rel) &&
                    string.Equals(rel.GetString(), "approve", StringComparison.OrdinalIgnoreCase) &&
                    link.TryGetProperty("href", out var href))
                {
                    approveUrl = href.GetString();
                    break;
                }
            }
        }

        approveUrl ??= $"{_options.CheckoutBaseUrl}?token={Uri.EscapeDataString(orderId)}";
        return new DirectPayoutSessionResult(orderId, approveUrl, $"{orderId}_paypal");
    }

    public async Task<bool> CaptureOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            return false;
        }

        if (_options.UseSimulation ||
            string.IsNullOrWhiteSpace(_options.ClientId) ||
            string.IsNullOrWhiteSpace(_options.ClientSecret))
        {
            return true;
        }

        var accessToken = await GetAccessTokenAsync(cancellationToken);
        var baseUrl = _options.BaseUrl.TrimEnd('/');

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{baseUrl}/v2/checkout/orders/{Uri.EscapeDataString(orderId.Trim())}/capture")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(responseJson);
            var status = doc.RootElement.TryGetProperty("status", out var statusProp)
                ? statusProp.GetString()
                : null;
            return string.Equals(status, "COMPLETED", StringComparison.OrdinalIgnoreCase);
        }

        // Treat already-captured orders as succeeded for idempotency
        if ((int)response.StatusCode == 422 &&
            responseJson.Contains("ORDER_ALREADY_CAPTURED", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static string AppendQueryParam(string url, string key, string value)
    {
        var separator = url.Contains('?') ? "&" : "?";
        return $"{url}{separator}{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}";
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")])
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("access_token").GetString()
               ?? throw new InvalidOperationException("PayPal OAuth response missing access_token.");
    }
}
