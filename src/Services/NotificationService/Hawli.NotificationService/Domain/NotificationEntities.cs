namespace Hawli.NotificationService.Domain;

/// <summary>
/// Write-owned by Notification Service (<c>notifications</c> table, HLD §6.1).
/// </summary>
public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>charity_followers</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class CharityFollowerReadModel
{
    public Guid FollowerUserId { get; set; }
    public Guid CharityUserId { get; set; }
}

/// <summary>
/// Read-only projection of <c>users</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class NotificationUserReadModel
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
}

/// <summary>
/// Read-only projection of <c>posts</c> (Write-Owned by Poster Service, HLD §6.2).
/// </summary>
public sealed class NotificationPostReadModel
{
    public Guid Id { get; set; }
    public Guid CreatorId { get; set; }
    public string? Title { get; set; }
}
