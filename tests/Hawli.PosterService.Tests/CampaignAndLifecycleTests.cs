using Hawli.PosterService.Campaigns;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.PosterService.Tests;

public class CampaignAndLifecycleTests
{
    private static PosterDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PosterDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PosterDbContext(options);
    }

    [Fact]
    public async Task Feed_SupportsSearchAndUrgencySorting()
    {
        await using var db = CreateDbContext();
        var creatorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        db.CreatorUsers.Add(new CreatorUserReadModel
        {
            Id = creatorId,
            FullName = "Hope Charity",
            UserType = "Charity",
            CharityStatus = "Approved",
            Status = "Active",
            PayoutStatus = "Verified"
        });

        db.Posts.AddRange(
            new Post
            {
                Id = Guid.NewGuid(),
                SubmissionId = Guid.NewGuid(),
                CreatorId = creatorId,
                Title = "Open Food Drive",
                Description = "Ongoing food relief",
                GoalAmount = 1000m,
                Status = PostStatuses.Active,
                Deadline = null,
                CreatedAt = now
            },
            new Post
            {
                Id = Guid.NewGuid(),
                SubmissionId = Guid.NewGuid(),
                CreatorId = creatorId,
                Title = "Urgent Medical Aid",
                Description = "Urgent surgery needed",
                GoalAmount = 2000m,
                Status = PostStatuses.Active,
                Deadline = now.AddDays(2),
                CreatedAt = now.AddHours(-2)
            });
        await db.SaveChangesAsync();

        var service = new CampaignService(db);

        var urgent = await service.GetFeedAsync(null, "urgent", null, 1, 10);
        Assert.Equal(2, urgent.TotalCount);
        Assert.Equal("Urgent Medical Aid", urgent.Items[0].Title);
        Assert.True(urgent.Items[0].IsVerifiedCharity);

        var searched = await service.GetFeedAsync("food", null, null, 1, 10);
        Assert.Single(searched.Items);
        Assert.Equal("Open Food Drive", searched.Items[0].Title);
    }

    [Fact]
    public async Task FollowingFeed_ReturnsOnlyPostsFromFollowedCharities()
    {
        await using var db = CreateDbContext();
        var indivId = Guid.NewGuid();
        var followedCharityId = Guid.NewGuid();
        var otherCharityId = Guid.NewGuid();

        db.CreatorUsers.AddRange(
            new CreatorUserReadModel { Id = indivId, FullName = "Ali", UserType = "Individual", Status = "Active", PayoutStatus = "Verified" },
            new CreatorUserReadModel { Id = followedCharityId, FullName = "Followed Charity", UserType = "Charity", CharityStatus = "Approved", Status = "Active", PayoutStatus = "Verified" },
            new CreatorUserReadModel { Id = otherCharityId, FullName = "Other Charity", UserType = "Charity", CharityStatus = "Approved", Status = "Active", PayoutStatus = "Verified" });

        db.CharityFollowers.Add(new CharityFollowerReadModel { FollowerUserId = indivId, CharityUserId = followedCharityId });
        db.Posts.AddRange(
            new Post { Id = Guid.NewGuid(), SubmissionId = Guid.NewGuid(), CreatorId = followedCharityId, Description = "Followed case", GoalAmount = 500m, Status = PostStatuses.Active, CreatedAt = DateTimeOffset.UtcNow },
            new Post { Id = Guid.NewGuid(), SubmissionId = Guid.NewGuid(), CreatorId = otherCharityId, Description = "Other case", GoalAmount = 500m, Status = PostStatuses.Active, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var service = new CampaignService(db);
        var result = await service.GetFollowingFeedAsync(indivId, 1, 10);

        Assert.True(result.Succeeded);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal("Followed case", item.Description);
    }

    [Fact]
    public async Task UpdatePost_EnforcesGoalGuard_AndSupportsEarlyClose()
    {
        await using var db = CreateDbContext();
        var creatorId = Guid.NewGuid();
        var postId = Guid.NewGuid();
        db.Posts.Add(new Post
        {
            Id = postId,
            SubmissionId = Guid.NewGuid(),
            CreatorId = creatorId,
            Description = "Initial",
            GoalAmount = 1000m,
            RaisedAmount = 600m,
            Status = PostStatuses.Active,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new CampaignService(db);

        var belowRaised = await service.UpdatePostAsync(
            postId,
            creatorId,
            new UpdatePostRequest(null, "Updated", 500m, null));
        Assert.False(belowRaised.Succeeded);
        Assert.Equal(CampaignErrorKind.Validation, belowRaised.ErrorKind);

        var closed = await service.UpdatePostAsync(
            postId,
            creatorId,
            new UpdatePostRequest("Final Title", "Updated story", 1200m, null, CloseEarly: true));
        Assert.True(closed.Succeeded);
        Assert.Equal(PostStatuses.Closed, closed.Value!.Status);
        Assert.Equal(1200m, closed.Value.GoalAmount);
    }

    [Fact]
    public async Task ExpirationWorker_MarksOnlyPassedDeadlinesCompleted()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<PosterDbContext>(o => o.UseInMemoryDatabase(dbName));
        var provider = services.BuildServiceProvider();
        var now = DateTimeOffset.UtcNow;

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PosterDbContext>();
            db.Posts.AddRange(
                new Post { Id = Guid.NewGuid(), SubmissionId = Guid.NewGuid(), CreatorId = Guid.NewGuid(), Description = "Expired", GoalAmount = 100m, Status = PostStatuses.Active, Deadline = now.AddHours(-1), CreatedAt = now.AddDays(-5) },
                new Post { Id = Guid.NewGuid(), SubmissionId = Guid.NewGuid(), CreatorId = Guid.NewGuid(), Description = "Future", GoalAmount = 100m, Status = PostStatuses.Active, Deadline = now.AddDays(5), CreatedAt = now.AddDays(-1) },
                new Post { Id = Guid.NewGuid(), SubmissionId = Guid.NewGuid(), CreatorId = Guid.NewGuid(), Description = "OpenEnded", GoalAmount = 100m, Status = PostStatuses.Active, Deadline = null, CreatedAt = now.AddDays(-10) });
            await db.SaveChangesAsync();
        }

        var worker = new PostExpirationWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PostExpirationWorker>.Instance);

        var expiredCount = await worker.ExpireDuePostsAsync(now);
        Assert.Equal(1, expiredCount);

        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<PosterDbContext>();
            var posts = await db.Posts.ToListAsync();
            Assert.Equal(PostStatuses.Completed, posts.Single(p => p.Description == "Expired").Status);
            Assert.Equal(PostStatuses.Active, posts.Single(p => p.Description == "Future").Status);
            Assert.Equal(PostStatuses.Active, posts.Single(p => p.Description == "OpenEnded").Status);
        }
    }
}
