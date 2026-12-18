namespace Hawli.BuildingBlocks.Contracts;

/// <summary>
/// Command published by the API Gateway to buffer post creation via RabbitMQ.
/// </summary>
public sealed record CreatePostCommand(
    Guid MessageId,
    Guid SubmissionId,
    Guid CreatorId,
    string? Title,
    string Story,
    decimal GoalAmount,
    string Currency,
    DateTimeOffset? Deadline,
    IReadOnlyList<PostMediaItem> MediaItems,
    DateTimeOffset EnqueuedAt,
    string? PaypalLink = null,
    string? BankIban = null,
    string? BankDetails = null);

/// <summary>
/// Media object key metadata uploaded directly to S3/MinIO prior to post submission.
/// </summary>
public sealed record PostMediaItem(
    string ObjectKey,
    string ContentType,
    long SizeBytes,
    int SortOrder);

/// <summary>
/// Command published by the API Gateway after verifying payment gateway webhook HMAC signatures.
/// </summary>
public sealed record ProcessPaymentWebhookCommand(
    Guid MessageId,
    string GatewayEventId,
    string EventType,
    string RawPayload,
    DateTimeOffset ReceivedAt);
