using Hawli.AdminService.Dashboard;
using Hawli.AdminService.Domain;
using Hawli.AdminService.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Hawli.AdminService.Tests;

public class DashboardServiceTests
{
    [Fact]
    public async Task GetDashboardAsync_AggregatesUsersPostsDonationsAndModeration()
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new AdminDbContext(options);

        var now = DateTimeOffset.UtcNow;
        var indivId = Guid.NewGuid();

        db.Users.AddRange(
            new AdminUserReadModel { Id = indivId, Email = "a@a.com", FullName = "Ali", UserType = "Individual", Status = "Active", CreatedAt = now },
            new AdminUserReadModel { Id = Guid.NewGuid(), Email = "b@b.com", FullName = "Banned", UserType = "Individual", Status = "Banned", CreatedAt = now },
            new AdminUserReadModel { Id = Guid.NewGuid(), Email = "c@c.org", FullName = "Verified", UserType = "Charity", CharityStatus = "Approved", Status = "Active", CreatedAt = now },
            new AdminUserReadModel { Id = Guid.NewGuid(), Email = "d@d.org", FullName = "Pending", UserType = "Charity", CharityStatus = "Pending", Status = "Active", CreatedAt = now });

        db.Posts.AddRange(
            new AdminPostReadModel { Id = Guid.NewGuid(), CreatorId = indivId, Status = "Active", Category = null, CreatedAt = now },
            new AdminPostReadModel { Id = Guid.NewGuid(), CreatorId = indivId, Status = "Completed", Category = "Medical", CreatedAt = now });

        db.Donations.AddRange(
            new AdminDonationReadModel { Id = Guid.NewGuid(), PostId = Guid.NewGuid(), DonorUserId = indivId, Amount = 100m, Status = "Succeeded", CreatedAt = now },
            new AdminDonationReadModel { Id = Guid.NewGuid(), PostId = Guid.NewGuid(), DonorUserId = null, Amount = 50m, Status = "Succeeded", CreatedAt = now },
            new AdminDonationReadModel { Id = Guid.NewGuid(), PostId = Guid.NewGuid(), DonorUserId = null, Amount = 999m, Status = "Failed", CreatedAt = now });

        db.Reports.AddRange(
            new Report { Id = Guid.NewGuid(), ReporterId = indivId, TargetType = "Post", TargetId = Guid.NewGuid(), Reason = "Spam", Status = ReportStatuses.Open, CreatedAt = now },
            new Report { Id = Guid.NewGuid(), ReporterId = indivId, TargetType = "User", TargetId = Guid.NewGuid(), Reason = "Abuse", Status = ReportStatuses.Resolved, CreatedAt = now });

        db.Issues.Add(new Issue { Id = Guid.NewGuid(), ReporterId = indivId, Subject = "Bug", Description = "Desc", Status = IssueStatuses.Open, CreatedAt = now });

        await db.SaveChangesAsync();

        var service = new DashboardService(db);
        var dto = await service.GetDashboardAsync(30);

        Assert.Equal(2, dto.Users.TotalIndividuals);
        Assert.Equal(1, dto.Users.VerifiedCharities);
        Assert.Equal(1, dto.Users.PendingCharities);
        Assert.Equal(1, dto.Users.BannedUsers);

        Assert.Equal(2, dto.Posts.TotalPosts);
        Assert.Equal(1, dto.Posts.ActivePosts);
        Assert.Equal(1, dto.Posts.CompletedPosts);
        Assert.Contains(dto.Posts.ByCategory, c => c.Category == "Uncategorized" && c.Count == 1);
        Assert.Contains(dto.Posts.ByCategory, c => c.Category == "Medical" && c.Count == 1);

        Assert.Equal(2, dto.Donations.TotalSucceededCount);
        Assert.Equal(150m, dto.Donations.TotalSucceededAmount);
        Assert.Equal(1, dto.Donations.RegisteredDonorCount);
        Assert.Equal(100m, dto.Donations.RegisteredDonorAmount);
        Assert.Equal(1, dto.Donations.GuestDonorCount);
        Assert.Equal(50m, dto.Donations.GuestDonorAmount);
        Assert.Single(dto.Donations.DailyVolume);

        Assert.Equal(1, dto.Moderation.OpenReports);
        Assert.Equal(1, dto.Moderation.ResolvedReports);
        Assert.Equal(1, dto.Moderation.OpenIssues);
        Assert.Equal(0, dto.Moderation.ResolvedIssues);
    }
}
