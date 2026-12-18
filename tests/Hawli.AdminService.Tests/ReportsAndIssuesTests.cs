using System.Text.Json;
using Hawli.AdminService.Domain;
using Hawli.AdminService.Persistence;
using Hawli.AdminService.ReportsAndIssues;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Hawli.AdminService.Tests;

public class ReportsAndIssuesTests
{
    private static AdminDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AdminDbContext(options);
    }

    [Fact]
    public async Task Reports_CreateFilterResolve_RecordsAuditLog_AndStagesOutboxEvent()
    {
        await using var db = CreateDbContext();
        var service = new ReportIssueService(db, new OutboxWriter(new CorrelationIdAccessor()));
        var reporterId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        var created = await service.CreateReportAsync(
            reporterId,
            new CreateReportRequest("Post", postId, "Misleading", "Fake photos"));
        Assert.True(created.Succeeded);
        Assert.Equal(ReportStatuses.Open, created.Value!.Status);

        var openList = await service.ListReportsAsync(ReportStatuses.Open, "Post");
        Assert.Single(openList);

        var resolved = await service.ResolveReportAsync(
            created.Value.Id,
            adminId,
            new ResolveReportRequest(ReportStatuses.Resolved, "Post removed"));
        Assert.True(resolved.Succeeded);
        Assert.Equal(ReportStatuses.Resolved, resolved.Value!.Status);
        Assert.Equal(adminId, resolved.Value.ResolvedByAdminId);

        var audit = await db.AuditLogs.SingleAsync();
        Assert.Equal(AdminActions.ResolveReport, audit.Action);
        Assert.Equal(created.Value.Id, audit.TargetId);

        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.RoutingKeys.ReportResolved, outbox.RoutingKey);
        var evt = JsonSerializer.Deserialize<ReportResolvedEvent>(outbox.Payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(reporterId, evt!.ReporterId);
        Assert.Equal(ReportStatuses.Resolved, evt.Resolution);
    }

    [Fact]
    public async Task Issues_CreateFilterAndResolve_RecordsAuditLog()
    {
        await using var db = CreateDbContext();
        var service = new ReportIssueService(db, new OutboxWriter(new CorrelationIdAccessor()));
        var reporterId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        var created = await service.CreateIssueAsync(
            reporterId,
            new CreateIssueRequest("Upload error", "Cannot upload video > 50MB"));
        Assert.True(created.Succeeded);
        Assert.Equal(IssueStatuses.Open, created.Value!.Status);

        var openIssues = await service.ListIssuesAsync(IssueStatuses.Open);
        Assert.Single(openIssues);

        var resolved = await service.ResolveIssueAsync(
            created.Value.Id,
            adminId,
            new ResolveIssueRequest(IssueStatuses.Resolved, "Fixed presign timeout"));
        Assert.True(resolved.Succeeded);
        Assert.Equal(IssueStatuses.Resolved, resolved.Value!.Status);
        Assert.Equal("Fixed presign timeout", resolved.Value.AdminNotes);

        var audit = await db.AuditLogs.SingleAsync();
        Assert.Equal(AdminActions.ResolveIssue, audit.Action);
    }
}
