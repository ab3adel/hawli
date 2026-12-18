using System.Text;
using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Hawli.BuildingBlocks.Messaging;

/// <summary>
/// Base <see cref="BackgroundService"/> for RabbitMQ consumers with bounded prefetch,
/// correlation ID propagation, exponential backoff retries, and dead-letter routing.
/// </summary>
public abstract class RabbitMqConsumerBase<TMessage> : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IRabbitMqConnectionProvider _connectionProvider;
    private readonly ICorrelationIdAccessor _correlationIdAccessor;
    private readonly RabbitMqOptions _options;
    private readonly ILogger _logger;
    private IModel? _channel;

    protected RabbitMqConsumerBase(
        IRabbitMqConnectionProvider connectionProvider,
        ICorrelationIdAccessor correlationIdAccessor,
        IOptions<RabbitMqOptions> options,
        ILogger logger)
    {
        _connectionProvider = connectionProvider;
        _correlationIdAccessor = correlationIdAccessor;
        _options = options.Value;
        _logger = logger;
    }

    protected abstract string QueueName { get; }
    protected abstract string ExchangeName { get; }
    protected abstract IReadOnlyList<string> RoutingKeys { get; }

    protected abstract Task HandleMessageAsync(TMessage message, Guid messageId, CancellationToken cancellationToken);

    protected virtual Task HandleMessageAsync(
        TMessage message,
        Guid messageId,
        string routingKey,
        CancellationToken cancellationToken) =>
        HandleMessageAsync(message, messageId, cancellationToken);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var connection = _connectionProvider.GetConnection();
        _channel = connection.CreateModel();

        RabbitMqTopologyBuilder.DeclareQueueWithDeadLetter(
            _channel,
            QueueName,
            ExchangeName,
            RoutingKeys.ToArray());

        _channel.BasicQos(prefetchSize: 0, prefetchCount: _options.PrefetchCount, global: false);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.Received += async (_, ea) => await OnMessageReceivedAsync(ea, stoppingToken);

        _channel.BasicConsume(queue: QueueName, autoAck: false, consumer: consumer);
        return Task.CompletedTask;
    }

    private async Task OnMessageReceivedAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        var correlationId = ExtractHeader(ea.BasicProperties?.Headers, HawliHeaders.CorrelationId)
                            ?? ea.BasicProperties?.CorrelationId
                            ?? Guid.NewGuid().ToString("N");

        var messageIdRaw = ExtractHeader(ea.BasicProperties?.Headers, HawliHeaders.MessageId)
                           ?? ea.BasicProperties?.MessageId;

        var messageId = Guid.TryParse(messageIdRaw, out var parsedId) ? parsedId : Guid.NewGuid();
        _correlationIdAccessor.CorrelationId = correlationId;

        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["CorrelationId"] = correlationId,
            ["MessageId"] = messageId,
            ["Queue"] = QueueName
        });

        try
        {
            var payload = Encoding.UTF8.GetString(ea.Body.ToArray());
            var message = JsonSerializer.Deserialize<TMessage>(payload, JsonOptions)
                          ?? throw new InvalidOperationException($"Deserialized null message from {QueueName}.");

            await ExecuteWithRetriesAsync(message, messageId, ea.RoutingKey, stoppingToken);
            _channel?.BasicAck(ea.DeliveryTag, multiple: false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Message {MessageId} on {Queue} failed after {MaxRetries} attempts; routing to DLQ.",
                messageId, QueueName, _options.MaxRetries);
            _channel?.BasicNack(ea.DeliveryTag, multiple: false, requeue: false);
        }
    }

    private async Task ExecuteWithRetriesAsync(TMessage message, Guid messageId, string routingKey, CancellationToken stoppingToken)
    {
        var maxAttempts = Math.Max(1, _options.MaxRetries);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await HandleMessageAsync(message, messageId, routingKey, stoppingToken);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && !stoppingToken.IsCancellationRequested)
            {
                var delay = TimeSpan.FromMilliseconds(200 * Math.Pow(2, attempt - 1));
                _logger.LogWarning(ex, "Attempt {Attempt}/{MaxAttempts} failed for {MessageId}; retrying in {DelayMs}ms.",
                    attempt, maxAttempts, messageId, delay.TotalMilliseconds);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private static string? ExtractHeader(IDictionary<string, object>? headers, string key)
    {
        if (headers is null || !headers.TryGetValue(key, out var raw) || raw is null)
        {
            return null;
        }

        return raw switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string text => text,
            _ => raw.ToString()
        };
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        base.Dispose();
    }
}
