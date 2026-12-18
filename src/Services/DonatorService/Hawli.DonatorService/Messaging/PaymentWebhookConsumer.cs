using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.DonatorService.Domain;
using Hawli.DonatorService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.DonatorService.Messaging;

public sealed class PaymentWebhookHandler
{
    public const string ConsumerName = "DonatorService.PaymentWebhook";

    private readonly DonatorDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly IOutboxWriter _outboxWriter;
    private readonly ILogger<PaymentWebhookHandler> _logger;

    public PaymentWebhookHandler(
        DonatorDbContext db,
        IProcessedMessageStore processedMessages,
        IOutboxWriter outboxWriter,
        ILogger<PaymentWebhookHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _outboxWriter = outboxWriter;
        _logger = logger;
    }

    public async Task<bool> HandleAsync(ProcessPaymentWebhookCommand command, Guid messageId, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed webhook message {MessageId}.", messageId);
            return false;
        }

        if (await _db.PaymentWebhookEvents.AnyAsync(e => e.GatewayEventId == command.GatewayEventId, cancellationToken))
        {
            _logger.LogDebug("Skipping duplicate gateway webhook event {GatewayEventId}.", command.GatewayEventId);
            _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
            await _db.SaveChangesAsync(cancellationToken);
            return false;
        }

        var gatewayPaymentId = ExtractGatewayPaymentId(command.RawPayload);
        Donation? donation = null;
        if (!string.IsNullOrWhiteSpace(gatewayPaymentId))
        {
            donation = await _db.Donations.FirstOrDefaultAsync(d => d.GatewayPaymentId == gatewayPaymentId, cancellationToken);
        }

        if (donation is null)
        {
            var customDonationId = ExtractCustomDonationId(command.RawPayload);
            if (customDonationId.HasValue)
            {
                donation = await _db.Donations.FirstOrDefaultAsync(d => d.Id == customDonationId.Value, cancellationToken);
            }
        }

        if (donation is null)
        {
            _logger.LogWarning(
                "Donation not found for webhook {GatewayEventId} (gatewayPaymentId: {GatewayPaymentId}).",
                command.GatewayEventId,
                gatewayPaymentId);
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var eventType = command.EventType.Trim().ToLowerInvariant();

        if ((eventType is "checkout.session.completed" && IsCheckoutSessionPaid(command.RawPayload)) ||
            eventType is "checkout.session.async_payment_succeeded" or "payment_intent.succeeded" or "payment.succeeded"
            or "payment.capture.completed" or "checkout.order.completed"
            or "payment_executed" or "payment_settled" or "pis.payment.settled" or "pis.payment.executed")
        {
            if (donation.Status != DonationStatuses.Succeeded)
            {
                donation.Status = DonationStatuses.Succeeded;

                string? displayName = null;
                if (!donation.IsAnonymous)
                {
                    if (donation.DonorUserId.HasValue)
                    {
                        var donor = await _db.Users.AsNoTracking()
                            .FirstOrDefaultAsync(u => u.Id == donation.DonorUserId.Value, cancellationToken);
                        displayName = donor?.FullName ?? "Hawli Supporter";
                    }
                    else
                    {
                        displayName = donation.GuestName;
                    }
                }

                var visibility = donation.IsAnonymous
                    ? DonationVisibilities.Secret
                    : (!string.IsNullOrWhiteSpace(donation.SupporterComment)
                        ? DonationVisibilities.NameAndComment
                        : DonationVisibilities.NameOnly);

                var evt = new DonationSucceededEvent(
                    Guid.NewGuid(),
                    donation.Id,
                    donation.PostId,
                    donation.DonorUserId,
                    donation.Amount,
                    donation.Currency,
                    visibility,
                    displayName,
                    donation.IsAnonymous ? null : donation.SupporterComment,
                    now);

                _outboxWriter.Stage(
                    _db,
                    HawliTopology.Exchanges.Events,
                    HawliTopology.RoutingKeys.DonationSucceeded,
                    evt,
                    evt.MessageId);
            }
        }
        else if (eventType is "checkout.session.expired" or "checkout.session.async_payment_failed"
                 or "payment_intent.payment_failed" or "payment.failed" or "payment.capture.denied" or "payment.capture.declined" or "checkout.order.voided"
                 or "payment_failed" or "pis.payment.failed" or "pis.payment.cancelled")
        {
            if (donation.Status == DonationStatuses.Pending)
            {
                donation.Status = DonationStatuses.Failed;
                var failedMsgId = Guid.NewGuid();
                _outboxWriter.Stage(
                    _db,
                    HawliTopology.Exchanges.Events,
                    "donation.failed",
                    new { MessageId = failedMsgId, DonationId = donation.Id, donation.PostId, FailedAt = now },
                    failedMsgId);
            }
        }
        else if (eventType is "charge.refunded" or "payment.refunded" or "payment.capture.refunded" or "pis.payment.refunded")
        {
            if (donation.Status == DonationStatuses.Succeeded)
            {
                donation.Status = DonationStatuses.Refunded;
                var refundedEvt = new DonationRefundedEvent(
                    Guid.NewGuid(),
                    donation.Id,
                    donation.PostId,
                    donation.Amount,
                    donation.Currency,
                    now);

                _outboxWriter.Stage(
                    _db,
                    HawliTopology.Exchanges.Events,
                    HawliTopology.RoutingKeys.DonationRefunded,
                    refundedEvt,
                    refundedEvt.MessageId);
            }
        }

        _db.PaymentWebhookEvents.Add(new PaymentWebhookEvent
        {
            Id = Guid.NewGuid(),
            GatewayEventId = command.GatewayEventId,
            EventType = command.EventType,
            Payload = command.RawPayload,
            ProcessedAt = now
        });

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string? ExtractGatewayPaymentId(string rawPayload)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            var root = doc.RootElement;

            if (root.TryGetProperty("gatewayPaymentId", out var gpid))
                return gpid.GetString();
            if (root.TryGetProperty("paymentIntentId", out var pi))
                return pi.GetString();
            if (root.TryGetProperty("payment_id", out var pisId))
                return pisId.GetString();
            if (root.TryGetProperty("resource_id", out var resId))
                return resId.GetString();
            if (root.TryGetProperty("resource", out var resource))
            {
                if (resource.TryGetProperty("supplementary_data", out var supp) &&
                    supp.TryGetProperty("related_ids", out var related) &&
                    related.TryGetProperty("order_id", out var orderId))
                    return orderId.GetString();
                if (resource.TryGetProperty("id", out var resourceId))
                    return resourceId.GetString();
            }
            if (root.TryGetProperty("data", out var data) &&
                data.TryGetProperty("object", out var obj) &&
                obj.TryGetProperty("id", out var objId))
                return objId.GetString();
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private static Guid? ExtractCustomDonationId(string rawPayload)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            var root = doc.RootElement;

            if (root.TryGetProperty("donationId", out var directId) &&
                Guid.TryParse(directId.GetString(), out var parsedDirect))
                return parsedDirect;

            if (root.TryGetProperty("metadata", out var metadata) &&
                metadata.TryGetProperty("donation_id", out var metaDonationId) &&
                Guid.TryParse(metaDonationId.GetString(), out var parsedMetaDonationId))
                return parsedMetaDonationId;

            if (root.TryGetProperty("data", out var data) &&
                data.TryGetProperty("object", out var obj))
            {
                if (obj.TryGetProperty("client_reference_id", out var clientRef) &&
                    Guid.TryParse(clientRef.GetString(), out var parsedClientRef))
                    return parsedClientRef;

                if (obj.TryGetProperty("metadata", out var objMetadata) &&
                    objMetadata.TryGetProperty("donation_id", out var objMetaDonationId) &&
                    Guid.TryParse(objMetaDonationId.GetString(), out var parsedObjMetaDonationId))
                    return parsedObjMetaDonationId;
            }

            if (root.TryGetProperty("resource", out var resource))
            {
                if (resource.TryGetProperty("custom_id", out var customId) &&
                    Guid.TryParse(customId.GetString(), out var parsedCustom))
                    return parsedCustom;

                if (resource.TryGetProperty("purchase_units", out var units) &&
                    units.ValueKind == JsonValueKind.Array)
                {
                    foreach (var unit in units.EnumerateArray())
                    {
                        if (unit.TryGetProperty("custom_id", out var unitCustom) &&
                            Guid.TryParse(unitCustom.GetString(), out var parsedUnitCustom))
                            return parsedUnitCustom;
                    }
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }

    private static bool IsCheckoutSessionPaid(string rawPayload)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawPayload);
            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("object", out var obj) &&
                obj.TryGetProperty("payment_status", out var statusProp))
            {
                var paymentStatus = statusProp.GetString();
                return string.Equals(paymentStatus, "paid", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(paymentStatus, "no_payment_required", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (JsonException)
        {
        }

        return true;
    }
}

public sealed class PaymentWebhookConsumer : RabbitMqConsumerBase<ProcessPaymentWebhookCommand>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PaymentWebhookConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<PaymentWebhookConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.DonatorWebhooks;
    protected override string ExchangeName => HawliTopology.Exchanges.Commands;
    protected override IReadOnlyList<string> RoutingKeys => [HawliTopology.RoutingKeys.PaymentWebhook];

    protected override async Task HandleMessageAsync(
        ProcessPaymentWebhookCommand message,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<PaymentWebhookHandler>();
        await handler.HandleAsync(message, messageId, cancellationToken);
    }
}
