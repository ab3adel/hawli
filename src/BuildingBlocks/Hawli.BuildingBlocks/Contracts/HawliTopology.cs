namespace Hawli.BuildingBlocks.Contracts;

/// <summary>
/// Standard message and HTTP header names propagated across Hawli services.
/// </summary>
public static class HawliHeaders
{
    public const string CorrelationId = "X-Correlation-Id";
    public const string MessageId = "X-Message-Id";
    public const string RetryCount = "X-Retry-Count";
}

/// <summary>
/// Authoritative RabbitMQ exchanges, routing keys, and queues defined in HLD §5.1.
/// </summary>
public static class HawliTopology
{
    public static class Exchanges
    {
        public const string Commands = "hawli.commands";
        public const string Events = "hawli.events";
        public const string DeadLetter = "hawli.dlx";
    }

    public static class RoutingKeys
    {
        public const string PostCreate = "post.create";
        public const string PaymentWebhook = "payment.webhook";

        public const string PostCreated = "post.created";
        public const string CommentCreated = "comment.created";
        public const string DonationSucceeded = "donation.succeeded";
        public const string DonationRefunded = "donation.refunded";
        public const string CharityApproved = "admin.charity.approved";
        public const string CharityRejected = "admin.charity.rejected";
        public const string PostDeleted = "admin.post.deleted";
        public const string UserBanned = "admin.user.banned";
        public const string UserUnbanned = "admin.user.unbanned";
        public const string ReportResolved = "report.resolved";
    }

    public static class Queues
    {
        public const string PosterCreatePost = "poster.create-post.q";
        public const string DonatorWebhooks = "donator.webhooks.q";
        public const string NotificationEvents = "notification.events.q";
        public const string PosterDonations = "poster.donations.q";
        public const string PosterModeration = "poster.moderation.q";
        public const string UserModeration = "user.moderation.q";
    }

    /// <summary>
    /// Returns the conventional dead-letter queue name (<c>&lt;queue&gt;.dlq</c>).
    /// </summary>
    public static string GetDeadLetterQueueName(string queueName) => $"{queueName}.dlq";
}
