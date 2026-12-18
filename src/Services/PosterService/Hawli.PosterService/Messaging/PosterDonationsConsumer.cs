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

public sealed class PosterDonationsHandler
{
    public const string ConsumerName = "PosterService.Donations";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly PosterDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly ILogger<PosterDonationsHandler> _logger;

    public PosterDonationsHandler(
        PosterDbContext db,
        IProcessedMessageStore processedMessages,
        ILogger<PosterDonationsHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _logger = logger;
    }

    public async Task HandleAsync(JsonElement payload, Guid messageId, string routingKey, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed donation event {MessageId}.", messageId);
            return;
        }

        switch (routingKey)
        {
            case HawliTopology.RoutingKeys.DonationSucceeded:
                var succeeded = payload.Deserialize<DonationSucceededEvent>(JsonOptions)
                                ?? throw new InvalidOperationException("Invalid DonationSucceededEvent payload.");
                await ApplyDonationSucceededAsync(succeeded, cancellationToken);
                break;

            case HawliTopology.RoutingKeys.DonationRefunded:
                var refunded = payload.Deserialize<DonationRefundedEvent>(JsonOptions)
                               ?? throw new InvalidOperationException("Invalid DonationRefundedEvent payload.");
                await ApplyDonationRefundedAsync(refunded, cancellationToken);
                break;

            default:
                _logger.LogDebug("Ignoring unhandled routing key {RoutingKey} on {Queue}.",
                    routingKey, HawliTopology.Queues.PosterDonations);
                return;
        }

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyDonationSucceededAsync(DonationSucceededEvent evt, CancellationToken cancellationToken)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == evt.PostId, cancellationToken);
        if (post is null)
        {
            _logger.LogWarning("Post {PostId} not found for DonationSucceededEvent {DonationId}.", evt.PostId, evt.DonationId);
            return;
        }

        post.RaisedAmount += evt.Amount;
        post.DonorCount += 1;

        if (!string.IsNullOrWhiteSpace(evt.CommentText) &&
            !string.Equals(evt.Visibility, "Secret", StringComparison.OrdinalIgnoreCase))
        {
            _db.Comments.Add(new Comment
            {
                Id = Guid.NewGuid(),
                PostId = evt.PostId,
                AuthorId = evt.DonorUserId,
                DonationId = evt.DonationId,
                GuestName = evt.DonorUserId is null ? evt.DonorDisplayName : null,
                Content = evt.CommentText.Trim(),
                IsDeleted = false,
                CreatedAt = evt.SucceededAt
            });
        }
    }

    private async Task ApplyDonationRefundedAsync(DonationRefundedEvent evt, CancellationToken cancellationToken)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == evt.PostId, cancellationToken);
        if (post is null)
        {
            _logger.LogWarning("Post {PostId} not found for DonationRefundedEvent {DonationId}.", evt.PostId, evt.DonationId);
            return;
        }

        post.RaisedAmount = Math.Max(0m, post.RaisedAmount - evt.Amount);
        post.DonorCount = Math.Max(0, post.DonorCount - 1);
    }
}

public sealed class PosterDonationsConsumer : RabbitMqConsumerBase<JsonElement>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PosterDonationsConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<PosterDonationsConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.PosterDonations;
    protected override string ExchangeName => HawliTopology.Exchanges.Events;
    protected override IReadOnlyList<string> RoutingKeys =>
    [
        HawliTopology.RoutingKeys.DonationSucceeded,
        HawliTopology.RoutingKeys.DonationRefunded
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
        var handler = scope.ServiceProvider.GetRequiredService<PosterDonationsHandler>();
        await handler.HandleAsync(message, messageId, routingKey, cancellationToken);
    }
}
