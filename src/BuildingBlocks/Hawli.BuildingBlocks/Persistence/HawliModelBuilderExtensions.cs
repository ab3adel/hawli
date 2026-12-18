using Microsoft.EntityFrameworkCore;

namespace Hawli.BuildingBlocks.Persistence;

/// <summary>
/// Implemented by service <see cref="DbContext"/> classes that stage transactional outbox messages.
/// </summary>
public interface IOutboxDbContext
{
    DbSet<OutboxMessage> OutboxMessages { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Implemented by service <see cref="DbContext"/> classes that track consumer idempotency.
/// </summary>
public interface IIdempotentDbContext
{
    DbSet<ProcessedMessage> ProcessedMessages { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Shared EF Core model mappings for <c>outbox_messages</c> and <c>processed_messages</c> (HLD §6.2).
/// </summary>
public static class HawliModelBuilderExtensions
{
    public static ModelBuilder ApplyHawliOutboxMapping(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Exchange).HasColumnName("exchange").HasMaxLength(120).IsRequired();
            entity.Property(x => x.RoutingKey).HasColumnName("routing_key").HasMaxLength(120).IsRequired();
            entity.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(100);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.PublishedAt).HasColumnName("published_at");
            entity.Property(x => x.RetryCount).HasColumnName("retry_count").HasDefaultValue(0);
            entity.Property(x => x.LastError).HasColumnName("last_error");

            entity.HasIndex(x => x.PublishedAt).HasDatabaseName("ix_outbox_messages_published_at");
        });

        return modelBuilder;
    }

    public static ModelBuilder ApplyHawliIdempotencyMapping(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProcessedMessage>(entity =>
        {
            entity.ToTable("processed_messages");
            entity.HasKey(x => new { x.MessageId, x.Consumer });

            entity.Property(x => x.MessageId).HasColumnName("message_id");
            entity.Property(x => x.Consumer).HasColumnName("consumer").HasMaxLength(150).IsRequired();
            entity.Property(x => x.ProcessedAt).HasColumnName("processed_at").IsRequired();
        });

        return modelBuilder;
    }
}
