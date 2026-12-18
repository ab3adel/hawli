using System.Text;
using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Hawli.BuildingBlocks.Messaging;

/// <summary>
/// Publishes integration commands and domain events to RabbitMQ with publisher confirms.
/// </summary>
public interface IMessagePublisher
{
    void Publish<T>(string exchange, string routingKey, T message, Guid? messageId = null, string? correlationId = null);
    void PublishRaw(string exchange, string routingKey, string jsonPayload, Guid messageId, string? correlationId = null);
}

public sealed class RabbitMqPublisher : IMessagePublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IRabbitMqConnectionProvider _connectionProvider;
    private readonly ICorrelationIdAccessor _correlationIdAccessor;
    private readonly RabbitMqOptions _options;

    public RabbitMqPublisher(
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options)
    {
        _connectionProvider = connectionProvider;
        _correlationIdAccessor = correlationIdAccessor;
        _options = options.Value;
    }

    public void Publish<T>(string exchange, string routingKey, T message, Guid? messageId = null, string? correlationId = null)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        PublishRaw(exchange, routingKey, json, messageId ?? Guid.NewGuid(), correlationId);
    }

    public void PublishRaw(string exchange, string routingKey, string jsonPayload, Guid messageId, string? correlationId = null)
    {
        var connection = _connectionProvider.GetConnection();
        using var channel = connection.CreateModel();

        RabbitMqTopologyBuilder.DeclareCoreExchanges(channel);
        channel.ConfirmSelect();

        var resolvedCorrelationId = correlationId ?? _correlationIdAccessor.CorrelationId ?? Guid.NewGuid().ToString("N");

        var props = channel.CreateBasicProperties();
        props.Persistent = true;
        props.ContentType = "application/json";
        props.MessageId = messageId.ToString("D");
        props.CorrelationId = resolvedCorrelationId;
        props.Headers = new Dictionary<string, object>
        {
            [HawliHeaders.CorrelationId] = resolvedCorrelationId,
            [HawliHeaders.MessageId] = messageId.ToString("D")
        };

        var body = Encoding.UTF8.GetBytes(jsonPayload);
        channel.BasicPublish(exchange: exchange, routingKey: routingKey, mandatory: false, basicProperties: props, body: body);
        channel.WaitForConfirmsOrDie(TimeSpan.FromSeconds(_options.PublisherConfirmTimeoutSeconds));
    }
}
