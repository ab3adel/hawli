using System.ComponentModel.DataAnnotations;

namespace Hawli.UserService.Charities;

public sealed record DocumentUploadUrlRequest(
    [Required, MaxLength(200)] string FileName,
    [Required, MaxLength(100)] string ContentType);

public sealed record DocumentUploadUrlResponse(
    string UploadUrl,
    string StorageKey,
    DateTimeOffset ExpiresAt);

public sealed record SubmitCharityDocumentRequest(
    [Required, MaxLength(40)] string DocumentType,
    [Required, MaxLength(500)] string StorageKey);

public sealed record CharityDocumentDto(
    Guid Id,
    string DocumentType,
    string StorageKey,
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAt);

public sealed record ApprovedCharityDto(
    Guid Id,
    string FullName,
    string? Bio,
    int FollowerCount,
    bool IsVerifiedCharity,
    DateTimeOffset CreatedAt);
