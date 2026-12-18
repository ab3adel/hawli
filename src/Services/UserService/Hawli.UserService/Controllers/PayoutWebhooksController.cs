using System.Text;
using System.Text.Json;
using Hawli.UserService.Payouts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.UserService.Controllers;

[ApiController]
[Route("api/webhooks/payout-onboarding")]
[AllowAnonymous]
public sealed class PayoutWebhooksController : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHmacSignatureVerifier _signatureVerifier;
    private readonly PayoutOnboardingService _payoutService;

    public PayoutWebhooksController(
        IHmacSignatureVerifier signatureVerifier,
        PayoutOnboardingService payoutService)
    {
        _signatureVerifier = signatureVerifier;
        _payoutService = payoutService;
    }

    [HttpPost]
    public async Task<IActionResult> HandleWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);

        var signature = Request.Headers["X-Webhook-Signature"].FirstOrDefault();
        if (!_signatureVerifier.Verify(rawBody, signature))
        {
            return Unauthorized(new { error = "Invalid webhook signature." });
        }

        var payload = JsonSerializer.Deserialize<PayoutOnboardingWebhookPayload>(rawBody, JsonOptions);
        if (payload is null || string.IsNullOrWhiteSpace(payload.PayoutAccountId))
        {
            return BadRequest(new { error = "Invalid webhook payload." });
        }

        var handled = await _payoutService.HandleWebhookAsync(payload, cancellationToken);
        return handled ? Ok(new { status = "processed" }) : NotFound(new { error = "Connected payout account not found." });
    }
}
