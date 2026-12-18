using System.Text.Json;
using Hawli.BuildingBlocks.Observability;
using Microsoft.EntityFrameworkCore;

namespace Hawli.BuildingBlocks.Persistence;

/// <summary>
/// Stages integration events into <c>outbox_messages</c> within the caller's active EF Core transaction.
/// </summary>
public interface IOutboxWriter
{
    OutboxMessage Stage<T>(IOutboxDbContext dbContext, string exchange, string routingKey, T payload, Guid? messageId = null);
}

public sealed class OutboxWriter : IOutboxWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ICorrelationIdAccessor _correlationIdAccessor;

    public OutboxWriter(ICorrelationIdAccessor correlationIdAccessor)
    {
        _correlationIdAccessor = correlationIdAccessor;
    }

    public OutboxMessage Stage<T>(IOutboxDbContext dbContext, string exchange, string routingKey, T payload, Guid? messageId = null)
    {
        var row = new OutboxMessage
        {
            Id = messageId ?? Guid.NewGuid(),
            EventType = typeof(T).Name,
            Exchange = exchange,
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(payload, JsonOptions),
            CorrelationId = _correlationIdAccessor.CorrelationId,
            CreatedAt = DateTimeOffset.UtcNow
        };

        dbContext.OutboxMessages.Add(row);
        return row;
    }
}

/// <summary>
/// Checks and records processed message IDs inside a consumer's PostgreSQL transaction.
/// </summary>
public interface IProcessedMessageStore
{
    Task<bool> HasBeenProcessedAsync(IIdempotentDbContext dbContext, Guid messageId, string consumer, CancellationToken cancellationToken = default);
    void MarkProcessed(IIdempotentDbContext dbContext, Guid messageId, string consumer);
}

public sealed class ProcessedMessageStore : IProcessedMessageStore
{
    public Task<bool> HasBeenProcessedAsync(
        IIdempotentDbContext dbContext,
        Guid messageId,
        string consumer,
        CancellationToken cancellationToken = default)
    {
        return dbContext.ProcessedMessages.AnyAsync(
            x => x.MessageId == messageId && x.Consumer == consumer,
            cancellationToken);
    }

    public void MarkProcessed(IIdempotentDbContext dbContext, Guid messageId, string consumer)
    {
        dbContext.ProcessedMessages.Add(new ProcessedMessage
        {
            MessageId = messageId,
            Consumer = consumer,
            ProcessedAt = DateTimeOffset.UtcNow
        });
    }
}
