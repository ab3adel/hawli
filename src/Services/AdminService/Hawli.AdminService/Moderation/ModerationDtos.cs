using System.ComponentModel.DataAnnotations;

namespace Hawli.AdminService.Moderation;

public sealed record ModerationReasonRequest(
    [Required, MinLength(2), MaxLength(1000)] string Reason);

public sealed record CharityDocumentReviewDto(
    Guid Id,
    string DocumentType,
    string Status,
    string ViewUrl,
    DateTimeOffset CreatedAt);

public sealed record PendingCharityDto(
    Guid CharityId,
    string Email,
    string OrganizationName,
    string CharityStatus,
    DateTimeOffset CreatedAt,
    IReadOnlyList<CharityDocumentReviewDto> Documents);

public sealed record AuditLogDto(
    Guid Id,
    Guid AdminId,
    string Action,
    string TargetType,
    Guid TargetId,
    string? Reason,
    DateTimeOffset CreatedAt);
