using Hawli.BuildingBlocks.Contracts;
using RabbitMQ.Client;

namespace Hawli.BuildingBlocks.Messaging;

/// <summary>
/// Declarative RabbitMQ exchange, queue, and dead-letter queue topology builder.
/// </summary>
public static class RabbitMqTopologyBuilder
{
    /// <summary>
    /// Declares the three core durable Hawli exchanges (<c>hawli.commands</c>, <c>hawli.events</c>, <c>hawli.dlx</c>).
    /// </summary>
    public static void DeclareCoreExchanges(IModel channel)
    {
        channel.ExchangeDeclare(HawliTopology.Exchanges.Commands, ExchangeType.Direct, durable: true, autoDelete: false);
        channel.ExchangeDeclare(HawliTopology.Exchanges.Events, ExchangeType.Topic, durable: true, autoDelete: false);
        channel.ExchangeDeclare(HawliTopology.Exchanges.DeadLetter, ExchangeType.Direct, durable: true, autoDelete: false);
    }

    /// <summary>
    /// Declares a durable queue with a paired dead-letter queue (<c>&lt;queue&gt;.dlq</c>) and binds it to the given routing keys.
    /// </summary>
    public static void DeclareQueueWithDeadLetter(
        IModel channel,
        string queueName,
        string exchange,
        params string[] routingKeys)
    {
        DeclareCoreExchanges(channel);

        var dlqName = HawliTopology.GetDeadLetterQueueName(queueName);
        channel.QueueDeclare(dlqName, durable: true, exclusive: false, autoDelete: false);
        channel.QueueBind(dlqName, HawliTopology.Exchanges.DeadLetter, dlqName);

        var args = new Dictionary<string, object>
        {
            ["x-dead-letter-exchange"] = HawliTopology.Exchanges.DeadLetter,
            ["x-dead-letter-routing-key"] = dlqName
        };

        channel.QueueDeclare(queueName, durable: true, exclusive: false, autoDelete: false, arguments: args);

        foreach (var routingKey in routingKeys)
        {
            channel.QueueBind(queueName, exchange, routingKey);
        }
    }
}
