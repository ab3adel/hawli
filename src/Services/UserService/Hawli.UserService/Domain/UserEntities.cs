namespace Hawli.UserService.Domain;

public static class UserRoles
{
    public const string User = "User";
    public const string Admin = "Admin";
}

public static class UserTypes
{
    public const string Individual = "Individual";
    public const string Charity = "Charity";
}

public static class UserStatuses
{
    public const string Active = "Active";
    public const string Banned = "Banned";
}

public static class CharityStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

public static class PayoutStatuses
{
    public const string NotConnected = "NotConnected";
    public const string Pending = "Pending";
    public const string Verified = "Verified";
}

public static class SocialPlatforms
{
    public const string LinkedIn = "LinkedIn";
    public const string X = "X";
    public const string Facebook = "Facebook";
    public const string Instagram = "Instagram";
    public const string Website = "Website";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        LinkedIn, X, Facebook, Instagram, Website
    };
}

public static class CharityDocumentTypes
{
    public const string Registration = "Registration";
    public const string Authorization = "Authorization";
    public const string TaxExempt = "TaxExempt";
    public const string Other = "Other";

    public static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        Registration, Authorization, TaxExempt, Other
    };
}

public static class CharityDocumentStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
}

/// <summary>
/// Write-owned by User Service (<c>users</c> table, HLD §6.1).
/// </summary>
public sealed class User
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? ContactPhone { get; set; }
    public string? ContactEmail { get; set; }
    public string? StudyInfo { get; set; }
    public string Role { get; set; } = UserRoles.User;
    public string UserType { get; set; } = UserTypes.Individual;
    public string? CharityStatus { get; set; }
    public int FollowerCount { get; set; }
    public string Status { get; set; } = UserStatuses.Active;
    public string? PayoutAccountId { get; set; }
    public string PayoutStatus { get; set; } = PayoutStatuses.NotConnected;
    public string? PaypalLink { get; set; }
    public string? BankIban { get; set; }
    public string? BankDetails { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<UserRefreshToken> RefreshTokens { get; set; } = new List<UserRefreshToken>();
    public ICollection<UserSocialLink> SocialLinks { get; set; } = new List<UserSocialLink>();
    public ICollection<CharityDocument> CharityDocuments { get; set; } = new List<CharityDocument>();
}

/// <summary>
/// Write-owned by User Service (<c>charity_documents</c> table, HLD §6.1).
/// </summary>
public sealed class CharityDocument
{
    public Guid Id { get; set; }
    public Guid CharityUserId { get; set; }
    public string DocumentType { get; set; } = CharityDocumentTypes.Other;
    public string StorageKey { get; set; } = string.Empty;
    public string Status { get; set; } = CharityDocumentStatuses.Pending;
    public string? RejectionReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public User CharityUser { get; set; } = null!;
}

/// <summary>
/// Write-owned by User Service (<c>charity_followers</c> table, HLD §6.1).
/// </summary>
public sealed class CharityFollower
{
    public Guid FollowerUserId { get; set; }
    public Guid CharityUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Write-owned by User Service (<c>user_social_links</c> table, HLD §6.1).
/// </summary>
public sealed class UserSocialLink
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Platform { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;

    public User User { get; set; } = null!;
}

/// <summary>
/// Write-owned by User Service (<c>user_refresh_tokens</c> table, HLD §6.2).
/// </summary>
public sealed class UserRefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ReplacedByTokenId { get; set; }

    public User User { get; set; } = null!;
}
