using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Engagement;
using Hawli.PosterService.Messaging;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.PosterService.Tests;

public class EngagementAndEventsTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static PosterDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PosterDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PosterDbContext(options);
    }

    [Fact]
    public async Task CommentsAndShares_CreateEmitOutbox_DeleteAndIncrementShareCount()
    {
        await using var db = CreateDbContext();
        var userId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        db.CreatorUsers.Add(new CreatorUserReadModel
        {
            Id = userId,
            FullName = "Sara",
            UserType = "Individual",
            Status = "Active",
            PayoutStatus = "Verified"
        });
        db.Posts.Add(new Post
        {
            Id = postId,
            SubmissionId = Guid.NewGuid(),
            CreatorId = Guid.NewGuid(),
            Description = "Campaign",
            GoalAmount = 500m,
            Status = PostStatuses.Active,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new EngagementService(db, new OutboxWriter(new CorrelationIdAccessor()));

        var added = await service.AddCommentAsync(postId, userId, new CreateCommentRequest("Praying for you!"));
        Assert.True(added.Succeeded);
        Assert.Equal("Sara", added.Value!.AuthorDisplayName);

        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.CommentCreated, outbox.RoutingKey);

        var share = await service.SharePostAsync(postId, userId, new SharePostRequest("WhatsApp"));
        Assert.True(share.Succeeded);
        Assert.Equal(1, share.Value!.ShareCount);

        var del = await service.DeleteCommentAsync(added.Value.Id, userId, isAdmin: false);
        Assert.True(del.Succeeded);

        var comments = await service.GetCommentsAsync(postId);
        Assert.Empty(comments.Value!);
    }

    [Fact]
    public async Task PosterDonationsHandler_HandlesSucceededWithGuestComment_AndRefund_Idempotently()
    {
        await using var db = CreateDbContext();
        var postId = Guid.NewGuid();
        db.Posts.Add(new Post
        {
            Id = postId,
            SubmissionId = Guid.NewGuid(),
            CreatorId = Guid.NewGuid(),
            Description = "Campaign",
            GoalAmount = 1000m,
            Status = PostStatuses.Active,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new PosterDonationsHandler(db, new ProcessedMessageStore(), NullLogger<PosterDonationsHandler>.Instance);

        var succeeded = new DonationSucceededEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            postId,
            DonorUserId: null,
            Amount: 150m,
            Currency: "USD",
            Visibility: "NameAndComment",
            DonorDisplayName: "Guest Omar",
            CommentText: "Stay strong!",
            SucceededAt: DateTimeOffset.UtcNow);

        var payload1 = JsonSerializer.SerializeToElement(succeeded, JsonOptions);
        await handler.HandleAsync(payload1, succeeded.MessageId, HawliTopology.RoutingKeys.DonationSucceeded, CancellationToken.None);
        // Duplicate delivery
        await handler.HandleAsync(payload1, succeeded.MessageId, HawliTopology.RoutingKeys.DonationSucceeded, CancellationToken.None);

        var post = await db.Posts.SingleAsync(p => p.Id == postId);
        Assert.Equal(150m, post.RaisedAmount);
        Assert.Equal(1, post.DonorCount);

        var comment = await db.Comments.SingleAsync();
        Assert.Null(comment.AuthorId);
        Assert.Equal("Guest Omar", comment.GuestName);
        Assert.Equal(succeeded.DonationId, comment.DonationId);
        Assert.Equal("Stay strong!", comment.Content);

        var refunded = new DonationRefundedEvent(Guid.NewGuid(), succeeded.DonationId, postId, 150m, "USD", DateTimeOffset.UtcNow);
        await handler.HandleAsync(
            JsonSerializer.SerializeToElement(refunded, JsonOptions),
            refunded.MessageId,
            HawliTopology.RoutingKeys.DonationRefunded,
            CancellationToken.None);

        post = await db.Posts.SingleAsync(p => p.Id == postId);
        Assert.Equal(0m, post.RaisedAmount);
        Assert.Equal(0, post.DonorCount);
    }

    [Fact]
    public async Task PosterModerationHandler_HandlesPostDeletedAndUserBannedIdempotently()
    {
        await using var db = CreateDbContext();
        var userId = Guid.NewGuid();
        var post1 = Guid.NewGuid();
        var post2 = Guid.NewGuid();

        db.Posts.AddRange(
            new Post { Id = post1, SubmissionId = Guid.NewGuid(), CreatorId = userId, Description = "P1", GoalAmount = 100m, Status = PostStatuses.Active, CreatedAt = DateTimeOffset.UtcNow },
            new Post { Id = post2, SubmissionId = Guid.NewGuid(), CreatorId = userId, Description = "P2", GoalAmount = 100m, Status = PostStatuses.Active, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var handler = new PosterModerationHandler(db, new ProcessedMessageStore(), NullLogger<PosterModerationHandler>.Instance);

        var delEvt = new PostDeletedByAdminEvent(Guid.NewGuid(), post1, userId, Guid.NewGuid(), "Spam", DateTimeOffset.UtcNow);
        await handler.HandleAsync(
            JsonSerializer.SerializeToElement(delEvt, JsonOptions),
            delEvt.MessageId,
            HawliTopology.RoutingKeys.PostDeleted,
            CancellationToken.None);

        Assert.Equal(PostStatuses.Deleted, (await db.Posts.SingleAsync(p => p.Id == post1)).Status);

        var banEvt = new UserBannedEvent(Guid.NewGuid(), userId, Guid.NewGuid(), "Abuse", DateTimeOffset.UtcNow);
        await handler.HandleAsync(
            JsonSerializer.SerializeToElement(banEvt, JsonOptions),
            banEvt.MessageId,
            HawliTopology.RoutingKeys.UserBanned,
            CancellationToken.None);

        Assert.Equal(PostStatuses.Closed, (await db.Posts.SingleAsync(p => p.Id == post2)).Status);
        Assert.Equal(PostStatuses.Deleted, (await db.Posts.SingleAsync(p => p.Id == post1)).Status);
    }
}
