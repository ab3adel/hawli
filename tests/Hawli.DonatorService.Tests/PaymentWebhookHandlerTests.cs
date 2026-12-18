using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.DonatorService.Domain;
using Hawli.DonatorService.Messaging;
using Hawli.DonatorService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.DonatorService.Tests;

public class PaymentWebhookHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static DonatorDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<DonatorDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new DonatorDbContext(options);
    }

    [Fact]
    public async Task HandleAsync_PaymentSucceeded_WithGuestComment_TransitionsAndStagesOutboxIdempotently()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        var donationId = Guid.NewGuid();

        db.Donations.Add(new Donation
        {
            Id = donationId,
            PostId = postId,
            DonorUserId = null,
            GuestName = "Guest Tariq",
            Amount = 200m,
            Currency = "USD",
            IsAnonymous = false,
            SupporterComment = "Blessings!",
            GatewayPaymentId = "pi_test_123",
            Status = DonationStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new PaymentWebhookHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor { CorrelationId = "corr-pay-1" }),
            NullLogger<PaymentWebhookHandler>.Instance);

        var cmd = new ProcessPaymentWebhookCommand(
            Guid.NewGuid(),
            "evt_pay_1",
            "payment.succeeded",
            "{\"eventId\":\"evt_pay_1\",\"eventType\":\"payment.succeeded\",\"gatewayPaymentId\":\"pi_test_123\"}",
            DateTimeOffset.UtcNow);

        Assert.True(await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None));
        // Duplicate delivery with different MessageId but same GatewayEventId
        Assert.False(await handler.HandleAsync(cmd with { MessageId = Guid.NewGuid() }, Guid.NewGuid(), CancellationToken.None));

        var donation = await db.Donations.SingleAsync(d => d.Id == donationId);
        Assert.Equal(DonationStatuses.Succeeded, donation.Status);

        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.DonationSucceeded, outbox.RoutingKey);
        var evt = JsonSerializer.Deserialize<DonationSucceededEvent>(outbox.Payload, JsonOptions);
        Assert.NotNull(evt);
        Assert.Equal("Guest Tariq", evt!.DonorDisplayName);
        Assert.Equal("Blessings!", evt.CommentText);
        Assert.Equal("NameAndComment", evt.Visibility);
    }

    [Fact]
    public async Task HandleAsync_FailedAndRefunded_TransitionsStatusAndStagesOutbox()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        var failedDonationId = Guid.NewGuid();
        var refundDonationId = Guid.NewGuid();

        db.Donations.AddRange(
            new Donation
            {
                Id = failedDonationId,
                PostId = postId,
                Amount = 50m,
                Currency = "USD",
                IsAnonymous = true,
                GatewayPaymentId = "pi_fail_1",
                Status = DonationStatuses.Pending,
                CreatedAt = DateTimeOffset.UtcNow
            },
            new Donation
            {
                Id = refundDonationId,
                PostId = postId,
                Amount = 100m,
                Currency = "USD",
                IsAnonymous = true,
                GatewayPaymentId = "pi_ref_1",
                Status = DonationStatuses.Succeeded,
                CreatedAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        var handler = new PaymentWebhookHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            NullLogger<PaymentWebhookHandler>.Instance);

        var failCmd = new ProcessPaymentWebhookCommand(
            Guid.NewGuid(),
            "evt_fail_1",
            "payment_intent.payment_failed",
            "{\"paymentIntentId\":\"pi_fail_1\"}",
            DateTimeOffset.UtcNow);
        Assert.True(await handler.HandleAsync(failCmd, failCmd.MessageId, CancellationToken.None));
        Assert.Equal(DonationStatuses.Failed, (await db.Donations.SingleAsync(d => d.Id == failedDonationId)).Status);

        var refCmd = new ProcessPaymentWebhookCommand(
            Guid.NewGuid(),
            "evt_ref_1",
            "charge.refunded",
            "{\"data\":{\"object\":{\"id\":\"pi_ref_1\"}}}",
            DateTimeOffset.UtcNow);
        Assert.True(await handler.HandleAsync(refCmd, refCmd.MessageId, CancellationToken.None));
        Assert.Equal(DonationStatuses.Refunded, (await db.Donations.SingleAsync(d => d.Id == refundDonationId)).Status);

        var outboxKeys = await db.OutboxMessages.Select(m => m.RoutingKey).ToListAsync();
        Assert.Contains("donation.failed", outboxKeys);
        Assert.Contains(HawliTopology.RoutingKeys.DonationRefunded, outboxKeys);
    }

    [Fact]
    public async Task HandleAsync_PayPalCaptureCompleted_TransitionsAndStagesOutbox()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        var donationId = Guid.NewGuid();

        db.Donations.Add(new Donation
        {
            Id = donationId,
            PostId = postId,
            GuestName = "Guest Nadia",
            Amount = 85m,
            Currency = "USD",
            IsAnonymous = false,
            SupporterComment = "With care",
            GatewayPaymentId = "pp_ord_abc123",
            Status = DonationStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new PaymentWebhookHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            NullLogger<PaymentWebhookHandler>.Instance);

        var payload = JsonSerializer.Serialize(new
        {
            id = "WH-PP-1",
            event_type = "PAYMENT.CAPTURE.COMPLETED",
            resource = new
            {
                id = "CAP-999",
                custom_id = donationId.ToString("D"),
                supplementary_data = new
                {
                    related_ids = new { order_id = "pp_ord_abc123" }
                }
            }
        });

        var cmd = new ProcessPaymentWebhookCommand(Guid.NewGuid(), "WH-PP-1", "PAYMENT.CAPTURE.COMPLETED", payload, DateTimeOffset.UtcNow);
        Assert.True(await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None));

        var donation = await db.Donations.SingleAsync(d => d.Id == donationId);
        Assert.Equal(DonationStatuses.Succeeded, donation.Status);
        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.DonationSucceeded, outbox.RoutingKey);
    }

    [Fact]
    public async Task HandleAsync_PisPaymentSettled_TransitionsAndStagesOutbox()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        var donationId = Guid.NewGuid();

        db.Donations.Add(new Donation
        {
            Id = donationId,
            PostId = postId,
            GuestName = "Guest Omar",
            Amount = 120m,
            Currency = "USD",
            IsAnonymous = false,
            GatewayPaymentId = "pis_pay_98765",
            Status = DonationStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new PaymentWebhookHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            NullLogger<PaymentWebhookHandler>.Instance);

        var payload = JsonSerializer.Serialize(new
        {
            event_id = "pis_evt_1",
            type = "payment_settled",
            payment_id = "pis_pay_98765",
            metadata = new { donation_id = donationId.ToString("D") }
        });

        var cmd = new ProcessPaymentWebhookCommand(Guid.NewGuid(), "pis_evt_1", "payment_settled", payload, DateTimeOffset.UtcNow);
        Assert.True(await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None));

        var donation = await db.Donations.SingleAsync(d => d.Id == donationId);
        Assert.Equal(DonationStatuses.Succeeded, donation.Status);
        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.DonationSucceeded, outbox.RoutingKey);
    }

    [Fact]
    public async Task HandleAsync_StripeCheckoutSessionCompleted_Paid_TransitionsAndStagesOutbox()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        var donationId = Guid.NewGuid();

        db.Donations.Add(new Donation
        {
            Id = donationId,
            PostId = postId,
            GuestName = "Guest Sami",
            Amount = 45m,
            Currency = "USD",
            IsAnonymous = false,
            GatewayPaymentId = "cs_test_session_1",
            Status = DonationStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new PaymentWebhookHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            NullLogger<PaymentWebhookHandler>.Instance);

        var payload = JsonSerializer.Serialize(new
        {
            id = "evt_stripe_cs_1",
            type = "checkout.session.completed",
            data = new
            {
                @object = new
                {
                    id = "cs_test_session_1",
                    payment_status = "paid",
                    client_reference_id = donationId.ToString("D"),
                    metadata = new { donation_id = donationId.ToString("D") }
                }
            }
        });

        var cmd = new ProcessPaymentWebhookCommand(Guid.NewGuid(), "evt_stripe_cs_1", "checkout.session.completed", payload, DateTimeOffset.UtcNow);
        Assert.True(await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None));

        var donation = await db.Donations.SingleAsync(d => d.Id == donationId);
        Assert.Equal(DonationStatuses.Succeeded, donation.Status);
        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.DonationSucceeded, outbox.RoutingKey);
    }
}
