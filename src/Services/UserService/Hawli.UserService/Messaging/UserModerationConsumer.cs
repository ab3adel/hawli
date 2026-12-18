using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.UserService.Messaging;

/// <summary>
/// Handles <c>admin.user.banned</c> and <c>admin.user.unbanned</c> events idempotently.
/// </summary>
public sealed class UserModerationHandler
{
    public const string ConsumerName = "UserService.Moderation";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly UserDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly ILogger<UserModerationHandler> _logger;

    public UserModerationHandler(
        UserDbContext db,
        IProcessedMessageStore processedMessages,
        ILogger<UserModerationHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _logger = logger;
    }

    public async Task HandleAsync(JsonElement payload, Guid messageId, string routingKey, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed moderation message {MessageId}.", messageId);
            return;
        }

        switch (routingKey)
        {
            case HawliTopology.RoutingKeys.UserBanned:
                var banned = payload.Deserialize<UserBannedEvent>(JsonOptions)
                             ?? throw new InvalidOperationException("Invalid UserBannedEvent payload.");
                await ApplyBanAsync(banned, cancellationToken);
                break;

            case HawliTopology.RoutingKeys.UserUnbanned:
                var unbanned = payload.Deserialize<UserUnbannedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid UserUnbannedEvent payload.");
                await ApplyUnbanAsync(unbanned, cancellationToken);
                break;

            case HawliTopology.RoutingKeys.CharityApproved:
                var approved = payload.Deserialize<CharityApprovedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid CharityApprovedEvent payload.");
                await ApplyCharityApprovedAsync(approved, cancellationToken);
                break;

            case HawliTopology.RoutingKeys.CharityRejected:
                var rejected = payload.Deserialize<CharityRejectedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid CharityRejectedEvent payload.");
                await ApplyCharityRejectedAsync(rejected, cancellationToken);
                break;

            default:
                _logger.LogDebug("Ignoring unhandled routing key {RoutingKey} on {Queue}.",
                    routingKey, HawliTopology.Queues.UserModeration);
                return;
        }

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyBanAsync(UserBannedEvent evt, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == evt.UserId, cancellationToken);
        if (user is null)
        {
            _logger.LogWarning("User {UserId} not found for ban event {MessageId}.", evt.UserId, evt.MessageId);
            return;
        }

        user.Status = UserStatuses.Banned;
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == evt.UserId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = evt.BannedAt;
        }
    }

    private async Task ApplyUnbanAsync(UserUnbannedEvent evt, CancellationToken cancellationToken)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == evt.UserId, cancellationToken);
        if (user is null)
        {
            _logger.LogWarning("User {UserId} not found for unban event {MessageId}.", evt.UserId, evt.MessageId);
            return;
        }

        user.Status = UserStatuses.Active;
    }

    private async Task ApplyCharityApprovedAsync(CharityApprovedEvent evt, CancellationToken cancellationToken)
    {
        var charity = await _db.Users.FirstOrDefaultAsync(u => u.Id == evt.CharityUserId, cancellationToken);
        if (charity is null)
        {
            _logger.LogWarning("Charity {CharityId} not found for approval event {MessageId}.",
                evt.CharityUserId, evt.MessageId);
            return;
        }

        charity.CharityStatus = CharityStatuses.Approved;

        var pendingDocs = await _db.CharityDocuments
            .Where(d => d.CharityUserId == evt.CharityUserId && d.Status == CharityDocumentStatuses.Pending)
            .ToListAsync(cancellationToken);

        foreach (var doc in pendingDocs)
        {
            doc.Status = CharityDocumentStatuses.Approved;
            doc.RejectionReason = null;
        }
    }

    private async Task ApplyCharityRejectedAsync(CharityRejectedEvent evt, CancellationToken cancellationToken)
    {
        var charity = await _db.Users.FirstOrDefaultAsync(u => u.Id == evt.CharityUserId, cancellationToken);
        if (charity is null)
        {
            _logger.LogWarning("Charity {CharityId} not found for rejection event {MessageId}.",
                evt.CharityUserId, evt.MessageId);
            return;
        }

        charity.CharityStatus = CharityStatuses.Rejected;

        var pendingDocs = await _db.CharityDocuments
            .Where(d => d.CharityUserId == evt.CharityUserId && d.Status == CharityDocumentStatuses.Pending)
            .ToListAsync(cancellationToken);

        foreach (var doc in pendingDocs)
        {
            doc.Status = CharityDocumentStatuses.Rejected;
            doc.RejectionReason = evt.Reason;
        }
    }
}

/// <summary>
/// RabbitMQ consumer for <c>user.moderation.q</c>.
/// </summary>
public sealed class UserModerationConsumer : RabbitMqConsumerBase<JsonElement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public UserModerationConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<UserModerationConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.UserModeration;
    protected override string ExchangeName => HawliTopology.Exchanges.Events;
    protected override IReadOnlyList<string> RoutingKeys =>
    [
        HawliTopology.RoutingKeys.UserBanned,
        HawliTopology.RoutingKeys.UserUnbanned,
        HawliTopology.RoutingKeys.CharityApproved,
        HawliTopology.RoutingKeys.CharityRejected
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
        var handler = scope.ServiceProvider.GetRequiredService<UserModerationHandler>();
        await handler.HandleAsync(message, messageId, routingKey, cancellationToken);
    }
}
