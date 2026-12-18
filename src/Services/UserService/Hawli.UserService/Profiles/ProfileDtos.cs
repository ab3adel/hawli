using System.ComponentModel.DataAnnotations;

namespace Hawli.UserService.Profiles;

public sealed record SocialLinkDto(
    [Required, MaxLength(30)] string Platform,
    [Required, MaxLength(500)] string Url);

public sealed record PublicProfileDto(
    Guid Id,
    string FullName,
    string? Bio,
    string? ContactPhone,
    string? ContactEmail,
    string? StudyInfo,
    string UserType,
    bool IsVerifiedCharity,
    string? CharityStatus,
    int? FollowerCount,
    string? PaypalLink,
    string? BankIban,
    string? BankDetails,
    IReadOnlyList<SocialLinkDto> SocialLinks,
    DateTimeOffset CreatedAt);

public sealed record MyProfileDto(
    Guid Id,
    string Email,
    string FullName,
    string? Bio,
    string? ContactPhone,
    string? ContactEmail,
    string? StudyInfo,
    string Role,
    string UserType,
    bool IsVerifiedCharity,
    string? CharityStatus,
    int FollowerCount,
    string Status,
    string? PayoutAccountId,
    string PayoutStatus,
    string? PaypalLink,
    string? BankIban,
    string? BankDetails,
    IReadOnlyList<SocialLinkDto> SocialLinks,
    DateTimeOffset CreatedAt);

public sealed record UpdateProfileRequest(
    [Required, MaxLength(200)] string FullName,
    string? Bio,
    [MaxLength(50)] string? ContactPhone,
    [EmailAddress, MaxLength(256)] string? ContactEmail,
    [MaxLength(300)] string? StudyInfo,
    [MaxLength(500)] string? PaypalLink = null,
    [MaxLength(64)] string? BankIban = null,
    [MaxLength(500)] string? BankDetails = null);

public sealed record UpdateSocialLinksRequest(
    [Required] IReadOnlyList<SocialLinkDto> SocialLinks);
