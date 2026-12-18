using System.ComponentModel.DataAnnotations;

namespace Hawli.PosterService.Campaigns;

public sealed record PostMediaDto(
    Guid Id,
    string MediaType,
    string StorageKey,
    string Url,
    int SortOrder);

public sealed record PostSummaryDto(
    Guid Id,
    Guid CreatorId,
    string CreatorName,
    string CreatorType,
    bool IsVerifiedCharity,
    string? Title,
    string Description,
    decimal GoalAmount,
    decimal RaisedAmount,
    string Currency,
    int DonorCount,
    int ShareCount,
    DateTimeOffset? Deadline,
    string Status,
    bool HasVerifiedPayout,
    string? PaypalLink,
    string? BankIban,
    string? BankDetails,
    IReadOnlyList<PostMediaDto> Media,
    DateTimeOffset CreatedAt);

public sealed record PagedPostsResponse(
    IReadOnlyList<PostSummaryDto> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record UpdatePostRequest(
    [MaxLength(200)] string? Title,
    [Required, MinLength(1), MaxLength(10000)] string Description,
    [Range(1, 100_000_000)] decimal? GoalAmount,
    DateTimeOffset? Deadline,
    bool CloseEarly = false,
    [MaxLength(500)] string? PaypalLink = null,
    [MaxLength(64)] string? BankIban = null,
    [MaxLength(500)] string? BankDetails = null);
