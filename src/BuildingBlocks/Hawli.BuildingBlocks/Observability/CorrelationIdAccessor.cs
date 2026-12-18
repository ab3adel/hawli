namespace Hawli.BuildingBlocks.Observability;

/// <summary>
/// Provides access to the current asynchronous flow's correlation ID.
/// </summary>
public interface ICorrelationIdAccessor
{
    string? CorrelationId { get; set; }
}

/// <summary>
/// AsyncLocal-backed correlation ID holder for HTTP and RabbitMQ execution scopes.
/// </summary>
public sealed class CorrelationIdAccessor : ICorrelationIdAccessor
{
    private static readonly AsyncLocal<string?> Current = new();

    public string? CorrelationId
    {
        get => Current.Value;
        set => Current.Value = value;
    }
}
