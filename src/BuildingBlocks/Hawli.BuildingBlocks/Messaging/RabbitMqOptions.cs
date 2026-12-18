namespace Hawli.BuildingBlocks.Messaging;

/// <summary>
/// Configuration options for RabbitMQ connections, consumers, and publisher confirms.
/// </summary>
public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "hawli";
    public string Password { get; set; } = "hawli_dev_password";
    public ushort PrefetchCount { get; set; } = 15;
    public int MaxRetries { get; set; } = 3;
    public int PublisherConfirmTimeoutSeconds { get; set; } = 5;
}
