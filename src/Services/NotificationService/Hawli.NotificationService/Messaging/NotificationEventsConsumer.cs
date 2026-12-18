using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.NotificationService.Domain;
using Hawli.NotificationService.Email;
using Hawli.NotificationService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.NotificationService.Messaging;

public sealed class NotificationEventsHandler
{
    public const string ConsumerName = "NotificationService.Events";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly NotificationDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<NotificationEventsHandler> _logger;

    public NotificationEventsHandler(
        NotificationDbContext db,
        IProcessedMessageStore processedMessages,
        IEmailSender emailSender,
        ILogger<NotificationEventsHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task HandleAsync(JsonElement payload, Guid messageId, string routingKey, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed notification event {MessageId}.", messageId);
            return;
        }

        var emailsToSend = new List<(Guid UserId, string Subject, string Body)>();

        switch (routingKey)
        {
            case HawliTopology.RoutingKeys.PostCreated:
                await HandlePostCreatedAsync(
                    payload.Deserialize<PostCreatedEvent>(JsonOptions)
                    ?? throw new InvalidOperationException("Invalid PostCreatedEvent."),
                    cancellationToken);
                break;

            case HawliTopology.RoutingKeys.CommentCreated:
                await HandleCommentCreatedAsync(
                    payload.Deserialize<CommentCreatedEvent>(JsonOptions)
                    ?? throw new InvalidOperationException("Invalid CommentCreatedEvent."));
                break;

            case HawliTopology.RoutingKeys.DonationSucceeded:
                await HandleDonationSucceededAsync(
                    payload.Deserialize<DonationSucceededEvent>(JsonOptions)
                    ?? throw new InvalidOperationException("Invalid DonationSucceededEvent."),
                    cancellationToken);
                break;

            case HawliTopology.RoutingKeys.DonationRefunded:
                await HandleDonationRefundedAsync(
                    payload.Deserialize<DonationRefundedEvent>(JsonOptions)
                    ?? throw new InvalidOperationException("Invalid DonationRefundedEvent."),
                    cancellationToken);
                break;

            case HawliTopology.RoutingKeys.CharityApproved:
                var approved = payload.Deserialize<CharityApprovedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid CharityApprovedEvent.");
                AddNotification(approved.CharityUserId, routingKey, "Charity Account Verified",
                    "Congratulations! Your charity account has been approved and can now publish campaigns.", approved.ApprovedAt);
                emailsToSend.Add((approved.CharityUserId, "Your Hawli Charity Account is Verified",
                    "Your charity verification documents have been approved."));
                break;

            case HawliTopology.RoutingKeys.CharityRejected:
                var rejected = payload.Deserialize<CharityRejectedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid CharityRejectedEvent.");
                AddNotification(rejected.CharityUserId, routingKey, "Charity Verification Update",
                    $"Your charity verification was rejected: {rejected.Reason}. Please upload updated documents.", rejected.RejectedAt);
                emailsToSend.Add((rejected.CharityUserId, "Hawli Charity Verification Update",
                    $"Your charity verification was rejected: {rejected.Reason}"));
                break;

            case HawliTopology.RoutingKeys.PostDeleted:
                var deleted = payload.Deserialize<PostDeletedByAdminEvent>(JsonOptions)
                              ?? throw new InvalidOperationException("Invalid PostDeletedByAdminEvent.");
                AddNotification(deleted.CreatorId, routingKey, "Campaign Removed by Moderator",
                    $"Your campaign was removed by an administrator: {deleted.Reason}.", deleted.DeletedAt);
                break;

            case HawliTopology.RoutingKeys.UserBanned:
                var banned = payload.Deserialize<UserBannedEvent>(JsonOptions)
                             ?? throw new InvalidOperationException("Invalid UserBannedEvent.");
                AddNotification(banned.UserId, routingKey, "Account Suspended",
                    $"Your account has been suspended: {banned.Reason}.", banned.BannedAt);
                emailsToSend.Add((banned.UserId, "Hawli Account Suspended",
                    $"Your account has been suspended: {banned.Reason}"));
                break;

            case HawliTopology.RoutingKeys.UserUnbanned:
                var unbanned = payload.Deserialize<UserUnbannedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid UserUnbannedEvent.");
                AddNotification(unbanned.UserId, routingKey, "Account Restored",
                    "Your Hawli account access has been restored.", unbanned.UnbannedAt);
                break;

            case HawliTopology.RoutingKeys.ReportResolved:
                var resolved = payload.Deserialize<ReportResolvedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid ReportResolvedEvent.");
                AddNotification(resolved.ReporterId, routingKey, "Report Update",
                    $"Your report has been marked as {resolved.Resolution}.", resolved.ResolvedAt);
                break;

            default:
                _logger.LogDebug("Ignoring unhandled routing key {RoutingKey} on {Queue}.",
                    routingKey, HawliTopology.Queues.NotificationEvents);
                return;
        }

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);

        foreach (var (userId, subject, body) in emailsToSend)
        {
            var recipient = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (recipient is not null && !string.IsNullOrWhiteSpace(recipient.Email))
            {
                await _emailSender.SendEmailAsync(recipient.Email, subject, body, cancellationToken);
            }
        }
    }

    private async Task HandlePostCreatedAsync(PostCreatedEvent evt, CancellationToken cancellationToken)
    {
        var campaignTitle = string.IsNullOrWhiteSpace(evt.Title) ? "your campaign" : $"\"{evt.Title}\"";
        AddNotification(
            evt.CreatorId,
            HawliTopology.RoutingKeys.PostCreated,
            "Campaign Published",
            $"Your campaign {campaignTitle} is now live on Hawli!",
            evt.CreatedAt);

        if (string.Equals(evt.CreatorType, "Charity", StringComparison.OrdinalIgnoreCase))
        {
            var charity = await _db.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == evt.CreatorId, cancellationToken);
            var charityName = charity?.FullName ?? "A charity you follow";

            var followerIds = await _db.CharityFollowers
                .AsNoTracking()
                .Where(f => f.CharityUserId == evt.CreatorId)
                .Select(f => f.FollowerUserId)
                .ToListAsync(cancellationToken);

            foreach (var followerId in followerIds)
            {
                AddNotification(
                    followerId,
                    "charity.new_case",
                    $"New Case from {charityName}",
                    $"{charityName} just published a new donation case{(string.IsNullOrWhiteSpace(evt.Title) ? "" : $": {evt.Title}")}.",
                    evt.CreatedAt);
            }
        }
    }

    private Task HandleCommentCreatedAsync(CommentCreatedEvent evt)
    {
        if (evt.AuthorUserId != evt.PostCreatorId)
        {
            AddNotification(
                evt.PostCreatorId,
                HawliTopology.RoutingKeys.CommentCreated,
                "New Comment on Your Campaign",
                "Someone left a new comment on your campaign.",
                evt.CreatedAt);
        }
        return Task.CompletedTask;
    }

    private async Task HandleDonationSucceededAsync(DonationSucceededEvent evt, CancellationToken cancellationToken)
    {
        var post = await _db.Posts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == evt.PostId, cancellationToken);
        if (post is not null)
        {
            var donorLabel = string.Equals(evt.Visibility, "Secret", StringComparison.OrdinalIgnoreCase)
                ? "An anonymous supporter"
                : (evt.DonorDisplayName ?? "A supporter");

            AddNotification(
                post.CreatorId,
                HawliTopology.RoutingKeys.DonationSucceeded,
                "New Donation Received!",
                $"{donorLabel} donated {evt.Amount:0.00} {evt.Currency} to {(string.IsNullOrWhiteSpace(post.Title) ? "your campaign" : post.Title)}.",
                evt.SucceededAt);
        }

        if (evt.DonorUserId.HasValue)
        {
            AddNotification(
                evt.DonorUserId.Value,
                HawliTopology.RoutingKeys.DonationSucceeded,
                "Donation Confirmed",
                $"Thank you! Your donation of {evt.Amount:0.00} {evt.Currency} has been confirmed.",
                evt.SucceededAt);
        }
    }

    private async Task HandleDonationRefundedAsync(DonationRefundedEvent evt, CancellationToken cancellationToken)
    {
        var post = await _db.Posts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == evt.PostId, cancellationToken);
        if (post is not null)
        {
            AddNotification(
                post.CreatorId,
                HawliTopology.RoutingKeys.DonationRefunded,
                "Donation Refunded",
                $"A donation of {evt.Amount:0.00} {evt.Currency} was refunded.",
                evt.RefundedAt);
        }
    }

    private void AddNotification(Guid userId, string type, string title, string body, DateTimeOffset createdAt)
    {
        Console.WriteLine("type" + type + "title" + title + "body" + body + "createdAt" + createdAt);
        _db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Type = type,
            Title = title,
            Body = body,
            IsRead = false,
            CreatedAt = createdAt
        });
    }
}

public sealed class NotificationEventsConsumer : RabbitMqConsumerBase<JsonElement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public NotificationEventsConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<NotificationEventsConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.NotificationEvents;
    protected override string ExchangeName => HawliTopology.Exchanges.Events;
    protected override IReadOnlyList<string> RoutingKeys =>
    [
        HawliTopology.RoutingKeys.PostCreated,
        HawliTopology.RoutingKeys.CommentCreated,
        HawliTopology.RoutingKeys.DonationSucceeded,
        HawliTopology.RoutingKeys.DonationRefunded,
        HawliTopology.RoutingKeys.CharityApproved,
        HawliTopology.RoutingKeys.CharityRejected,
        HawliTopology.RoutingKeys.PostDeleted,
        HawliTopology.RoutingKeys.UserBanned,
        HawliTopology.RoutingKeys.UserUnbanned,
        HawliTopology.RoutingKeys.ReportResolved
    ];

    protected override Task HandleMessageAsync(JsonElement message, Guid messageId, CancellationToken cancellationToken)
        => Task.CompletedTask;

    protected override async Task HandleMessageAsync(
        JsonElement message,
        Guid messageId,
        string routingKey,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<NotificationEventsHandler>();
        await handler.HandleAsync(message, messageId, routingKey, cancellationToken);
    }
}
