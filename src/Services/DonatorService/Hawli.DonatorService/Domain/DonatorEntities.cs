namespace Hawli.DonatorService.Domain;

public static class DonationStatuses
{
    public const string Pending = "Pending";
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string Refunded = "Refunded";
}

public static class DonationVisibilities
{
    public const string Secret = "Secret";
    public const string NameOnly = "NameOnly";
    public const string NameAndComment = "NameAndComment";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Secret, NameOnly, NameAndComment
    };
}

/// <summary>
/// Write-owned by Donator Service (<c>donations</c> table, HLD §6.1).
/// </summary>
public sealed class Donation
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid? DonorUserId { get; set; }
    public string? GuestName { get; set; }
    public string? GuestEmail { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public bool IsAnonymous { get; set; }
    public string? SupporterComment { get; set; }
    public string GatewayPaymentId { get; set; } = string.Empty;
    public string Status { get; set; } = DonationStatuses.Pending;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>posts</c> (Write-Owned by Poster Service, HLD §6.2).
/// </summary>
public sealed class DonatorPostReadModel
{
    public Guid Id { get; set; }
    public Guid CreatorId { get; set; }
    public string? Title { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset? Deadline { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? PaypalLink { get; set; }
    public string? BankIban { get; set; }
}

/// <summary>
/// Read-only projection of <c>users</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class DonatorUserReadModel
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? PayoutAccountId { get; set; }
    public string PayoutStatus { get; set; } = string.Empty;
}

/// <summary>
/// Write-owned by Donator Service (<c>payment_webhook_events</c> table, HLD §6.2).
/// </summary>
public sealed class PaymentWebhookEvent
{
    public Guid Id { get; set; }
    public string GatewayEventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; set; }
}
