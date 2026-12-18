using Hawli.BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hawli.BuildingBlocks.Persistence;

/// <summary>
/// Periodically flushes unpublished rows from <c>outbox_messages</c> to RabbitMQ.
/// </summary>
public sealed class OutboxPublisherWorker<TDbContext> : BackgroundService
    where TDbContext : DbContext, IOutboxDbContext
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMessagePublisher _publisher;
    private readonly ILogger<OutboxPublisherWorker<TDbContext>> _logger;

    public OutboxPublisherWorker(
        IServiceScopeFactory scopeFactory,
        IMessagePublisher publisher,
        ILogger<OutboxPublisherWorker<TDbContext>> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await FlushBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error while flushing outbox_messages batch.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    public async Task<int> FlushBatchAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TDbContext>();

        var pending = await dbContext.OutboxMessages
            .Where(x => x.PublishedAt == null)
            .OrderBy(x => x.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return 0;
        }

        var publishedCount = 0;
        foreach (var message in pending)
        {
            try
            {
                _publisher.PublishRaw(
                    message.Exchange,
                    message.RoutingKey,
                    message.Payload,
                    message.Id,
                    message.CorrelationId);

                message.PublishedAt = DateTimeOffset.UtcNow;
                message.LastError = null;
                publishedCount++;
            }
            catch (Exception ex)
            {
                message.RetryCount++;
                message.LastError = ex.Message;
                _logger.LogWarning(ex, "Failed to publish outbox message {OutboxId} ({RoutingKey}).",
                    message.Id, message.RoutingKey);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return publishedCount;
    }
}
