using System.Text;
using System.Text.Json;
using Hawli.ApiGateway.Ingestion;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Hawli.ApiGateway.Controllers;

[ApiController]
[Route("api/webhooks/payments")]
[AllowAnonymous]
public sealed class PaymentWebhookIngestionController : ControllerBase
{
    private readonly IPaymentWebhookSignatureVerifier _verifier;
    private readonly IPayPalWebhookVerifier _payPalVerifier;
    private readonly IPisWebhookVerifier _pisVerifier;
    private readonly IMessagePublisher _publisher;
    private readonly PaymentWebhookOptions _options;
    private readonly ILogger<PaymentWebhookIngestionController> _logger;

    public PaymentWebhookIngestionController(
        IPaymentWebhookSignatureVerifier verifier,
        IPayPalWebhookVerifier payPalVerifier,
        IPisWebhookVerifier pisVerifier,
        IMessagePublisher publisher,
        IOptions<PaymentWebhookOptions> options,
        ILogger<PaymentWebhookIngestionController> logger)
    {
        _verifier = verifier;
        _payPalVerifier = payPalVerifier;
        _pisVerifier = pisVerifier;
        _publisher = publisher;
        _options = options.Value;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> IngestPaymentWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawPayload = await reader.ReadToEndAsync(cancellationToken);

        var signature = Request.Headers["Stripe-Signature"].FirstOrDefault()
                        ?? Request.Headers[_options.SignatureHeaderName].FirstOrDefault();
        if (!_verifier.Verify(rawPayload, signature))
        {
            _logger.LogWarning(
                "Rejected payment webhook at /api/webhooks/payments due to invalid signature (hasStripeHeader={HasStripeHeader}).",
                Request.Headers.ContainsKey("Stripe-Signature"));
            return Unauthorized(new { error = "Invalid payment webhook signature." });
        }

        return ParseAndPublishWebhook(
            rawPayload,
            "eventId", "id",
            "eventType", "type",
            "Webhook payload must include eventId/id and eventType/type.");
    }

    [HttpPost("paypal")]
    public async Task<IActionResult> IngestPayPalWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawPayload = await reader.ReadToEndAsync(cancellationToken);

        if (!await _payPalVerifier.VerifyAsync(rawPayload, Request.Headers, cancellationToken))
        {
            return Unauthorized(new { error = "Invalid PayPal webhook signature." });
        }

        return ParseAndPublishWebhook(
            rawPayload,
            "id", "eventId",
            "event_type", "eventType",
            "PayPal webhook payload must include id/eventId and event_type/eventType.");
    }

    [HttpPost("pis")]
    public async Task<IActionResult> IngestPisWebhook(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawPayload = await reader.ReadToEndAsync(cancellationToken);

        if (!_pisVerifier.Verify(rawPayload, Request.Headers))
        {
            return Unauthorized(new { error = "Invalid PIS webhook signature." });
        }

        return ParseAndPublishWebhook(
            rawPayload,
            "event_id", "eventId",
            "type", "eventType",
            "PIS webhook payload must include event_id/eventId and type/eventType.");
    }

    private IActionResult ParseAndPublishWebhook(
        string rawPayload,
        string primaryEventIdField,
        string fallbackEventIdField,
        string primaryEventTypeField,
        string fallbackEventTypeField,
        string missingFieldsError)
    {
        string gatewayEventId;
        string eventType;
        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            var root = doc.RootElement;

            gatewayEventId = root.TryGetProperty(primaryEventIdField, out var eid) ? eid.GetString() ?? string.Empty
                : root.TryGetProperty(fallbackEventIdField, out var idProp) ? idProp.GetString() ?? string.Empty
                : string.Empty;

            eventType = root.TryGetProperty(primaryEventTypeField, out var et) ? et.GetString() ?? string.Empty
                : root.TryGetProperty(fallbackEventTypeField, out var typeProp) ? typeProp.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (JsonException)
        {
            return BadRequest(new { error = "Malformed JSON payload." });
        }

        if (string.IsNullOrWhiteSpace(gatewayEventId) || string.IsNullOrWhiteSpace(eventType))
        {
            return BadRequest(new { error = missingFieldsError });
        }

        var messageId = Guid.NewGuid();
        var command = new ProcessPaymentWebhookCommand(
            messageId,
            gatewayEventId,
            eventType,
            rawPayload,
            DateTimeOffset.UtcNow);

        _publisher.Publish(
            HawliTopology.Exchanges.Commands,
            HawliTopology.RoutingKeys.PaymentWebhook,
            command,
            messageId);

        _logger.LogInformation(
            "Accepted payment webhook {GatewayEventId} ({EventType}) -> published message {MessageId} to {RoutingKey}.",
            gatewayEventId,
            eventType,
            messageId,
            HawliTopology.RoutingKeys.PaymentWebhook);

        return Ok(new { status = "accepted", messageId });
    }
}
