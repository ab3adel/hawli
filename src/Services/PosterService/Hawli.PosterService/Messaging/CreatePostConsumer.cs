using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Media;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.PosterService.Messaging;

public sealed class CreatePostHandler
{
    public const string ConsumerName = "PosterService.CreatePost";

    private readonly PosterDbContext _db;
    private readonly IProcessedMessageStore _processedMessages;
    private readonly IOutboxWriter _outboxWriter;
    private readonly IMediaStorageClient _mediaStorage;
    private readonly ILogger<CreatePostHandler> _logger;

    public CreatePostHandler(
        PosterDbContext db,
        IProcessedMessageStore processedMessages,
        IOutboxWriter outboxWriter,
        IMediaStorageClient mediaStorage,
        ILogger<CreatePostHandler> logger)
    {
        _db = db;
        _processedMessages = processedMessages;
        _outboxWriter = outboxWriter;
        _mediaStorage = mediaStorage;
        _logger = logger;
    }

    public async Task<bool> HandleAsync(CreatePostCommand command, Guid messageId, CancellationToken cancellationToken)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, messageId, ConsumerName, cancellationToken))
        {
            _logger.LogDebug("Skipping already processed CreatePostCommand {MessageId}.", messageId);
            return false;
        }

        var existingBySubmission = await _db.Posts
            .AnyAsync(p => p.SubmissionId == command.SubmissionId, cancellationToken);
        if (existingBySubmission)
        {
            _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
            await _db.SaveChangesAsync(cancellationToken);
            return false;
        }

        var creator = await _db.CreatorUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == command.CreatorId, cancellationToken);

        var effectivePaypal = !string.IsNullOrWhiteSpace(command.PaypalLink) ? command.PaypalLink.Trim() : creator?.PaypalLink;
        var effectiveIban = !string.IsNullOrWhiteSpace(command.BankIban) ? command.BankIban.Replace(" ", "").Trim().ToUpperInvariant() : creator?.BankIban;
        var effectiveBankDetails = !string.IsNullOrWhiteSpace(command.BankDetails) ? command.BankDetails.Trim() : creator?.BankDetails;

        if (!IsEligibleCreator(creator, effectivePaypal, effectiveIban))
        {
            _logger.LogWarning(
                "Creator {CreatorId} is not eligible to publish post {SubmissionId} (Status={Status}, Payout={Payout}, Type={Type}, Charity={Charity}).",
                command.CreatorId,
                command.SubmissionId,
                creator?.Status,
                creator?.PayoutStatus,
                creator?.UserType,
                creator?.CharityStatus);

            _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
            await _db.SaveChangesAsync(cancellationToken);
            return false;
        }

        var postId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var post = new Post
        {
            Id = postId,
            SubmissionId = command.SubmissionId,
            CreatorId = command.CreatorId,
            Title = command.Title,
            Category = null,
            Description = command.Story,
            GoalAmount = command.GoalAmount,
            RaisedAmount = 0m,
            Currency = command.Currency,
            DonorCount = 0,
            ShareCount = 0,
            Deadline = command.Deadline,
            Status = PostStatuses.Active,
            PaypalLink = effectivePaypal,
            BankIban = effectiveIban,
            BankDetails = effectiveBankDetails,
            CreatedAt = now
        };

        foreach (var item in command.MediaItems.OrderBy(m => m.SortOrder))
        {
            var mediaType = item.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
                ? MediaTypes.Video
                : MediaTypes.Image;

            post.Media.Add(new PostMedia
            {
                Id = Guid.NewGuid(),
                PostId = postId,
                MediaType = mediaType,
                StorageKey = item.ObjectKey,
                Url = _mediaStorage.BuildPublicUrl(item.ObjectKey),
                SortOrder = item.SortOrder
            });
        }

        _db.Posts.Add(post);

        var createdEvent = new PostCreatedEvent(
            Guid.NewGuid(),
            postId,
            command.SubmissionId,
            command.CreatorId,
            creator!.UserType,
            post.Title,
            now);

        _outboxWriter.Stage(
            _db,
            HawliTopology.Exchanges.Events,
            HawliTopology.RoutingKeys.PostCreated,
            createdEvent,
            createdEvent.MessageId);

        _processedMessages.MarkProcessed(_db, messageId, ConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static bool IsEligibleCreator(CreatorUserReadModel? creator, string? effectivePaypal, string? effectiveIban)
    {
        if (creator is null)
        {
            return false;
        }

        if (!string.Equals(creator.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var hasPayoutMethod =
            string.Equals(creator.PayoutStatus, "Verified", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(effectivePaypal) ||
            !string.IsNullOrWhiteSpace(effectiveIban);

        if (!hasPayoutMethod)
        {
            return false;
        }

        if (string.Equals(creator.UserType, "Charity", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(creator.CharityStatus, "Approved", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}

public sealed class CreatePostConsumer : RabbitMqConsumerBase<CreatePostCommand>
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CreatePostConsumer(
        IServiceScopeFactory scopeFactory,
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger<CreatePostConsumer> logger)
        : base(connectionProvider, correlationIdAccessor, options, logger)
    {
        _scopeFactory = scopeFactory;
    }

    protected override string QueueName => HawliTopology.Queues.PosterCreatePost;
    protected override string ExchangeName => HawliTopology.Exchanges.Commands;
    protected override IReadOnlyList<string> RoutingKeys => [HawliTopology.RoutingKeys.PostCreate];

    protected override async Task HandleMessageAsync(
        CreatePostCommand message,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<CreatePostHandler>();
        await handler.HandleAsync(message, messageId, cancellationToken);
    }
}
