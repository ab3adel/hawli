using Hawli.BuildingBlocks.Messaging;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hawli.BuildingBlocks;

/// <summary>
/// Service collection registration helpers for Hawli messaging, observability, and outbox/idempotency.
/// </summary>
public static class BuildingBlocksExtensions
{
    public static IServiceCollection AddHawliMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHawliCorrelationId();
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.SectionName));
        services.AddSingleton<IRabbitMqConnectionProvider, RabbitMqConnectionProvider>();
        services.AddSingleton<IMessagePublisher, RabbitMqPublisher>();
        services.AddSingleton<IOutboxWriter, OutboxWriter>();
        services.AddSingleton<IProcessedMessageStore, ProcessedMessageStore>();
        return services;
    }

    public static IServiceCollection AddHawliOutboxPublisher<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext, IOutboxDbContext
    {
        services.AddHostedService<OutboxPublisherWorker<TDbContext>>();
        return services;
    }
}
