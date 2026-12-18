using Hawli.AdminService.Domain;
using Hawli.AdminService.Moderation;
using Hawli.AdminService.Persistence;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.AdminService.Tests;

public class ModerationServiceTests
{
    private static AdminDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AdminDbContext(options);
    }

    private static ModerationService CreateService(AdminDbContext db) =>
        new(db, new OutboxWriter(new CorrelationIdAccessor()), new MinioAdminDocumentStorageClient(Options.Create(new AdminStorageOptions())));

    [Fact]
    public async Task PendingCharities_ApproveAndReject_StagesOutboxAndAuditLogs()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        db.Users.Add(new AdminUserReadModel
        {
            Id = charityId,
            Email = "pending@charity.org",
            FullName = "Pending Relief",
            UserType = "Charity",
            CharityStatus = "Pending",
            Status = "Active",
            CreatedAt = DateTimeOffset.UtcNow
        });
        db.CharityDocuments.Add(new AdminCharityDocumentReadModel
        {
            Id = Guid.NewGuid(),
            CharityUserId = charityId,
            DocumentType = "Registration",
            StorageKey = $"charities/{charityId:D}/reg.pdf",
            Status = "Pending",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);

        var pending = await service.GetPendingCharitiesAsync();
        var item = Assert.Single(pending);
        var doc = Assert.Single(item.Documents);
        Assert.Contains("hawli-charity-docs", doc.ViewUrl);

        Assert.True((await service.ApproveCharityAsync(charityId, adminId)).Succeeded);
        Assert.True((await service.RejectCharityAsync(charityId, adminId, "Expired document")).Succeeded);

        var auditActions = await db.AuditLogs.Select(a => a.Action).ToListAsync();
        Assert.Contains(AdminActions.ApproveCharity, auditActions);
        Assert.Contains(AdminActions.RejectCharity, auditActions);

        var routingKeys = await db.OutboxMessages.Select(o => o.RoutingKey).ToListAsync();
        Assert.Contains(HawliTopology.RoutingKeys.CharityApproved, routingKeys);
        Assert.Contains(HawliTopology.RoutingKeys.CharityRejected, routingKeys);
    }

    [Fact]
    public async Task ModerationActions_DeletePost_BanUnbanUser_WriteAuditLogsAndEvents()
    {
        await using var db = CreateDbContext();
        var userId = Guid.NewGuid();
        var postId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        db.Users.Add(new AdminUserReadModel
        {
            Id = userId,
            Email = "user@example.com",
            FullName = "Bad Actor",
            UserType = "Individual",
            Status = "Active",
            CreatedAt = DateTimeOffset.UtcNow
        });
        db.Posts.Add(new AdminPostReadModel
        {
            Id = postId,
            CreatorId = userId,
            Title = "Scam",
            Status = "Active",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);

        Assert.True((await service.DeletePostAsync(postId, adminId, "Fraudulent campaign")).Succeeded);
        Assert.True((await service.BanUserAsync(userId, adminId, "Repeated violations")).Succeeded);
        Assert.True((await service.UnbanUserAsync(userId, adminId, "Appeal accepted")).Succeeded);

        var routingKeys = await db.OutboxMessages.Select(o => o.RoutingKey).ToListAsync();
        Assert.Contains(HawliTopology.RoutingKeys.PostDeleted, routingKeys);
        Assert.Contains(HawliTopology.RoutingKeys.UserBanned, routingKeys);
        Assert.Contains(HawliTopology.RoutingKeys.UserUnbanned, routingKeys);

        Assert.Equal(3, await db.AuditLogs.CountAsync());
    }
}
