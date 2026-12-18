using System.ComponentModel.DataAnnotations;

namespace Hawli.PosterService.Engagement;

public sealed record CommentDto(
    Guid Id,
    Guid PostId,
    Guid? AuthorId,
    string AuthorDisplayName,
    bool IsVerifiedDonorComment,
    string Content,
    DateTimeOffset CreatedAt);

public sealed record CreateCommentRequest(
    [Required, MinLength(1), MaxLength(2000)] string Content);

public sealed record SharePostRequest(
    [MaxLength(40)] string? Channel = "Link");

public sealed record SharePostResponse(
    Guid PostId,
    int ShareCount);
