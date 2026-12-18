namespace Hawli.PosterService.Domain;

public static class PostStatuses
{
    public const string Active = "Active";
    public const string Completed = "Completed";
    public const string Closed = "Closed";
    public const string Deleted = "Deleted";
}

public static class MediaTypes
{
    public const string Image = "Image";
    public const string Video = "Video";
}

/// <summary>
/// Write-owned by Poster Service (<c>posts</c> table, HLD §6.1).
/// </summary>
public sealed class Post
{
    public Guid Id { get; set; }
    public Guid SubmissionId { get; set; }
    public Guid CreatorId { get; set; }
    public string? Title { get; set; }
    public string? Category { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal GoalAmount { get; set; }
    public decimal RaisedAmount { get; set; }
    public string Currency { get; set; } = "USD";
    public int DonorCount { get; set; }
    public int ShareCount { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public string Status { get; set; } = PostStatuses.Active;
    public string? PaypalLink { get; set; }
    public string? BankIban { get; set; }
    public string? BankDetails { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<PostMedia> Media { get; set; } = new List<PostMedia>();
}

/// <summary>
/// Write-owned by Poster Service (<c>post_media</c> table, HLD §6.1).
/// </summary>
public sealed class PostMedia
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public string MediaType { get; set; } = MediaTypes.Image;
    public string StorageKey { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public Post Post { get; set; } = null!;
}

/// <summary>
/// Read-only projection of <c>users</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class CreatorUserReadModel
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string UserType { get; set; } = string.Empty;
    public string? CharityStatus { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PayoutStatus { get; set; } = string.Empty;
    public string? PaypalLink { get; set; }
    public string? BankIban { get; set; }
    public string? BankDetails { get; set; }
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
/// Write-owned by Poster Service (<c>comments</c> table, HLD §6.1).
/// </summary>
public sealed class Comment
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid? AuthorId { get; set; }
    public Guid? DonationId { get; set; }
    public string? GuestName { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public Post Post { get; set; } = null!;
}

/// <summary>
/// Write-owned by Poster Service (<c>post_shares</c> table, HLD §6.2).
/// </summary>
public sealed class PostShare
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
    public string Channel { get; set; } = "Link";
    public DateTimeOffset CreatedAt { get; set; }
}
