namespace Hawli.BuildingBlocks.Contracts;

/// <summary>
/// Published by Poster Service when a queued campaign post is persisted and goes live.
/// </summary>
public sealed record PostCreatedEvent(
    Guid MessageId,
    Guid PostId,
    Guid SubmissionId,
    Guid CreatorId,
    string CreatorType,
    string? Title,
    DateTimeOffset CreatedAt);

/// <summary>
/// Published by Poster Service when a comment is added to a campaign post.
/// </summary>
public sealed record CommentCreatedEvent(
    Guid MessageId,
    Guid CommentId,
    Guid PostId,
    Guid AuthorUserId,
    Guid PostCreatorId,
    DateTimeOffset CreatedAt);

/// <summary>
/// Published by Donator Service when a payment webhook confirms a succeeded donation.
/// </summary>
public sealed record DonationSucceededEvent(
    Guid MessageId,
    Guid DonationId,
    Guid PostId,
    Guid? DonorUserId,
    decimal Amount,
    string Currency,
    string Visibility,
    string? DonorDisplayName,
    string? CommentText,
    DateTimeOffset SucceededAt);

/// <summary>
/// Published by Donator Service when a donation is refunded.
/// </summary>
public sealed record DonationRefundedEvent(
    Guid MessageId,
    Guid DonationId,
    Guid PostId,
    decimal Amount,
    string Currency,
    DateTimeOffset RefundedAt);

/// <summary>
/// Published by Admin Service when a Charity account is approved.
/// </summary>
public sealed record CharityApprovedEvent(
    Guid MessageId,
    Guid CharityUserId,
    Guid AdminId,
    DateTimeOffset ApprovedAt);

/// <summary>
/// Published by Admin Service when a Charity account is rejected.
/// </summary>
public sealed record CharityRejectedEvent(
    Guid MessageId,
    Guid CharityUserId,
    Guid AdminId,
    string Reason,
    DateTimeOffset RejectedAt);

/// <summary>
/// Published by Admin Service when a post is soft-deleted during moderation.
/// </summary>
public sealed record PostDeletedByAdminEvent(
    Guid MessageId,
    Guid PostId,
    Guid CreatorId,
    Guid AdminId,
    string Reason,
    DateTimeOffset DeletedAt);

/// <summary>
/// Published by Admin Service when a user is banned.
/// </summary>
public sealed record UserBannedEvent(
    Guid MessageId,
    Guid UserId,
    Guid AdminId,
    string Reason,
    DateTimeOffset BannedAt);

/// <summary>
/// Published by Admin Service when a user ban is lifted.
/// </summary>
public sealed record UserUnbannedEvent(
    Guid MessageId,
    Guid UserId,
    Guid AdminId,
    DateTimeOffset UnbannedAt);

/// <summary>
/// Published by Admin Service when a user report is resolved or dismissed.
/// </summary>
public sealed record ReportResolvedEvent(
    Guid MessageId,
    Guid ReportId,
    Guid ReporterId,
    string TargetType,
    Guid TargetId,
    string Resolution,
    DateTimeOffset ResolvedAt);
