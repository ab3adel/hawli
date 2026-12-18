using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.PosterService.Messaging;

public sealed class PosterModerationHandler
{
    public const string ConsumerName = "PosterService.Moderation";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly PosterDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly ILogger<PosterModerationHandler> _logger;

    public PosterModerationHandler(
        PosterDbContext db,
        IProcessedMessageStore processedMessages,
        ILogger<PosterModerationHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _logger = logger;
    }

    public async Task HandleAsync(JsonElement payload, Guid messageId, string routingKey, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed moderation event {MessageId}.", messageId);
            return;
        }

        switch (routingKey)
        {
            case HawliTopology.RoutingKeys.PostDeleted:
                var deleted = payload.Deserialize<PostDeletedByAdminEvent>(JsonOptions)
                              ?? throw new InvalidOperationException("Invalid PostDeletedByAdminEvent payload.");
                var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == deleted.PostId, cancellationToken);
                if (post is not null)
                {
                    post.Status = PostStatuses.Deleted;
                }
                break;

            case HawliTopology.RoutingKeys.UserBanned:
                var banned = payload.Deserialize<UserBannedEvent>(JsonOptions)
                             ?? throw new InvalidOperationException("Invalid UserBannedEvent payload.");
                var activePosts = await _db.Posts
                    .Where(p => p.CreatorId == banned.UserId && p.Status == PostStatuses.Active)
                    .ToListAsync(cancellationToken);
                foreach (var p in activePosts)
                {
                    p.Status = PostStatuses.Closed;
                }
                break;

            default:
                _logger.LogDebug("Ignoring unhandled routing key {RoutingKey} on {Queue}.",
                    routingKey, HawliTopology.Queues.PosterModeration);
                return;
        }

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class PosterModerationConsumer : RabbitMqConsumerBase<JsonElement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PosterModerationConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<PosterModerationConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.PosterModeration;
    protected override string ExchangeName => HawliTopology.Exchanges.Events;
    protected override IReadOnlyList<string> RoutingKeys =>
    [
        HawliTopology.RoutingKeys.PostDeleted,
        HawliTopology.RoutingKeys.UserBanned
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
        var handler = scope.ServiceProvider.GetRequiredService<PosterModerationHandler>();
        await handler.HandleAsync(message, messageId, routingKey, cancellationToken);
    }
}
