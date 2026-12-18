using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.BuildingBlocks.Tests;

public class OutboxAndIdempotencyTests
{
    private sealed class TestDbContext : DbContext, IOutboxDbContext, IIdempotentDbContext
    {
        public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }

        public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
        public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyHawliOutboxMapping();
            modelBuilder.ApplyHawliIdempotencyMapping();
        }
    }

    private sealed class FakePublisher : IMessagePublisher
    {
        public List<(string Exchange, string RoutingKey, string Payload, Guid MessageId, string? CorrelationId)> Published { get; } = [];

        public void Publish<T>(string exchange, string routingKey, T message, Guid? messageId = null, string? correlationId = null)
            => throw new NotImplementedException();

        public void PublishRaw(string exchange, string routingKey, string jsonPayload, Guid messageId, string? correlationId = null)
        {
            Published.Add((exchange, routingKey, jsonPayload, messageId, correlationId));
        }
    }

    [Fact]
    public void ModelBuilder_ConfiguresTableNamesAndCompositeKey()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        using var db = new TestDbContext(options);

        var outboxEntity = db.Model.FindEntityType(typeof(OutboxMessage))!;
        Assert.Equal("outbox_messages", outboxEntity.GetTableName());

        var processedEntity = db.Model.FindEntityType(typeof(ProcessedMessage))!;
        Assert.Equal("processed_messages", processedEntity.GetTableName());
        var pkProps = processedEntity.FindPrimaryKey()!.Properties.Select(p => p.Name).ToArray();
        Assert.Equal([nameof(ProcessedMessage.MessageId), nameof(ProcessedMessage.Consumer)], pkProps);
    }

    [Fact]
    public async Task OutboxWriter_And_Worker_StageAndFlushMessages()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<TestDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();

        var accessor = new CorrelationIdAccessor { CorrelationId = "corr-outbox-1" };
        var writer = new OutboxWriter(accessor);
        var evt = new PostCreatedEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Individual", "Help", DateTimeOffset.UtcNow);

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            writer.Stage(db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.PostCreated, evt, evt.MessageId);
            await db.SaveChangesAsync();
        }

        var fakePublisher = new FakePublisher();
        var worker = new OutboxPublisherWorker<TestDbContext>(
            provider.GetRequiredService<IServiceScopeFactory>(),
            fakePublisher,
            NullLogger<OutboxPublisherWorker<TestDbContext>>.Instance);

        var flushed = await worker.FlushBatchAsync();

        Assert.Equal(1, flushed);
        Assert.Single(fakePublisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Events, fakePublisher.Published[0].Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PostCreated, fakePublisher.Published[0].RoutingKey);
        Assert.Equal("corr-outbox-1", fakePublisher.Published[0].CorrelationId);

        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<TestDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.NotNull(row.PublishedAt);
        }
    }

    [Fact]
    public async Task ProcessedMessageStore_DetectsDuplicatesPerConsumer()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        await using var db = new TestDbContext(options);
        var store = new ProcessedMessageStore();
        var msgId = Guid.NewGuid();

        Assert.False(await store.HasBeenProcessedAsync(db, msgId, "PosterService"));
        store.MarkProcessed(db, msgId, "PosterService");
        await db.SaveChangesAsync();

        Assert.True(await store.HasBeenProcessedAsync(db, msgId, "PosterService"));
        Assert.False(await store.HasBeenProcessedAsync(db, msgId, "NotificationService"));
    }
}
