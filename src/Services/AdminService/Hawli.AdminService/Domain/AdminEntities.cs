namespace Hawli.AdminService.Domain;

public static class ReportTargetTypes
{
    public const string Post = "Post";
    public const string Comment = "Comment";
    public const string User = "User";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Post, Comment, User
    };
}

public static class ReportStatuses
{
    public const string Open = "Open";
    public const string InReview = "InReview";
    public const string Resolved = "Resolved";
    public const string Dismissed = "Dismissed";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Open, InReview, Resolved, Dismissed
    };
}

public static class IssueStatuses
{
    public const string Open = "Open";
    public const string InReview = "InReview";
    public const string Resolved = "Resolved";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Open, InReview, Resolved
    };
}

public static class AdminActions
{
    public const string ApproveCharity = "ApproveCharity";
    public const string RejectCharity = "RejectCharity";
    public const string DeletePost = "DeletePost";
    public const string DeleteComment = "DeleteComment";
    public const string BanUser = "BanUser";
    public const string UnbanUser = "UnbanUser";
    public const string ResolveReport = "ResolveReport";
    public const string ResolveIssue = "ResolveIssue";
}

/// <summary>
/// Write-owned by Admin & Reporting Service (<c>reports</c> table, HLD §6.1).
/// </summary>
public sealed class Report
{
    public Guid Id { get; set; }
    public Guid ReporterId { get; set; }
    public string TargetType { get; set; } = ReportTargetTypes.Post;
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Details { get; set; }
    public string Status { get; set; } = ReportStatuses.Open;
    public Guid? ResolvedByAdminId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Write-owned by Admin & Reporting Service (<c>issues</c> table, HLD §6.1).
/// </summary>
public sealed class Issue
{
    public Guid Id { get; set; }
    public Guid ReporterId { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = IssueStatuses.Open;
    public string? AdminNotes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Write-owned by Admin & Reporting Service (<c>admin_audit_logs</c> table, HLD §6.1).
/// </summary>
public sealed class AdminAuditLog
{
    public Guid Id { get; set; }
    public Guid AdminId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>users</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class AdminUserReadModel
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string UserType { get; set; } = string.Empty;
    public string? CharityStatus { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>charity_documents</c> (Write-Owned by User Service, HLD §6.2).
/// </summary>
public sealed class AdminCharityDocumentReadModel
{
    public Guid Id { get; set; }
    public Guid CharityUserId { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>posts</c> (Write-Owned by Poster Service, HLD §6.2).
/// </summary>
public sealed class AdminPostReadModel
{
    public Guid Id { get; set; }
    public Guid CreatorId { get; set; }
    public string? Title { get; set; }
    public string? Category { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>comments</c> (Write-Owned by Poster Service, HLD §6.2).
/// </summary>
public sealed class AdminCommentReadModel
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid? AuthorId { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Read-only projection of <c>donations</c> (Write-Owned by Donator Service, HLD §6.2).
/// </summary>
public sealed class AdminDonationReadModel
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid? DonorUserId { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
