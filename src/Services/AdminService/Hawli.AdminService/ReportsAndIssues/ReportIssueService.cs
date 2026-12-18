using Hawli.AdminService.Domain;
using Hawli.AdminService.Persistence;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.AdminService.ReportsAndIssues;

public enum AdminErrorKind
{
    NotFound,
    Validation
}

public sealed record AdminResult<T>(bool Succeeded, T? Value, AdminErrorKind? ErrorKind, string? ErrorMessage)
{
    public static AdminResult<T> Ok(T value) => new(true, value, null, null);
    public static AdminResult<T> Fail(AdminErrorKind kind, string message) => new(false, default, kind, message);
}

public sealed class ReportIssueService
{
    private readonly AdminDbContext _db;
    private readonly IOutboxWriter _outboxWriter;

    public ReportIssueService(AdminDbContext db, IOutboxWriter outboxWriter)
    {
        _db = db;
        _outboxWriter = outboxWriter;
    }

    public async Task<AdminResult<ReportDto>> CreateReportAsync(
        Guid reporterId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!ReportTargetTypes.Allowed.Contains(request.TargetType.Trim()))
        {
            return AdminResult<ReportDto>.Fail(
                AdminErrorKind.Validation,
                "TargetType must be 'Post', 'Comment', or 'User'.");
        }

        var normalizedType = ReportTargetTypes.Allowed.First(
            t => t.Equals(request.TargetType.Trim(), StringComparison.OrdinalIgnoreCase));

        var report = new Report
        {
            Id = Guid.NewGuid(),
            ReporterId = reporterId,
            TargetType = normalizedType,
            TargetId = request.TargetId,
            Reason = request.Reason.Trim(),
            Details = request.Details?.Trim(),
            Status = ReportStatuses.Open,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Reports.Add(report);
        await _db.SaveChangesAsync(cancellationToken);

        return AdminResult<ReportDto>.Ok(ToReportDto(report));
    }

    public async Task<IReadOnlyList<ReportDto>> ListReportsAsync(
        string? status,
        string? targetType,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Reports.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(r => r.Status == status.Trim());
        }

        if (!string.IsNullOrWhiteSpace(targetType))
        {
            query = query.Where(r => r.TargetType == targetType.Trim());
        }

        var items = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
        return items.Select(ToReportDto).ToList();
    }

    public async Task<AdminResult<ReportDto>> ResolveReportAsync(
        Guid reportId,
        Guid adminId,
        ResolveReportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!ReportStatuses.Allowed.Contains(request.Status.Trim()) ||
            string.Equals(request.Status.Trim(), ReportStatuses.Open, StringComparison.OrdinalIgnoreCase))
        {
            return AdminResult<ReportDto>.Fail(
                AdminErrorKind.Validation,
                "Status must be 'InReview', 'Resolved', or 'Dismissed'.");
        }

        var report = await _db.Reports.FirstOrDefaultAsync(r => r.Id == reportId, cancellationToken);
        if (report is null)
        {
            return AdminResult<ReportDto>.Fail(AdminErrorKind.NotFound, "Report not found.");
        }

        var normalizedStatus = ReportStatuses.Allowed.First(
            s => s.Equals(request.Status.Trim(), StringComparison.OrdinalIgnoreCase));
        var now = DateTimeOffset.UtcNow;

        report.Status = normalizedStatus;
        report.ResolvedByAdminId = adminId;

        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.ResolveReport,
            TargetType = "Report",
            TargetId = report.Id,
            Reason = request.ResolutionNotes?.Trim() ?? normalizedStatus,
            CreatedAt = now
        });

        if (normalizedStatus is ReportStatuses.Resolved or ReportStatuses.Dismissed)
        {
            var evt = new ReportResolvedEvent(
                Guid.NewGuid(),
                report.Id,
                report.ReporterId,
                report.TargetType,
                report.TargetId,
                normalizedStatus,
                now);

            _outboxWriter.Stage(
                _db,
                HawliTopology.Exchanges.Events,
                HawliTopology.RoutingKeys.ReportResolved,
                evt,
                evt.MessageId);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<ReportDto>.Ok(ToReportDto(report));
    }

    public async Task<AdminResult<IssueDto>> CreateIssueAsync(
        Guid reporterId,
        CreateIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        var issue = new Issue
        {
            Id = Guid.NewGuid(),
            ReporterId = reporterId,
            Subject = request.Subject.Trim(),
            Description = request.Description.Trim(),
            Status = IssueStatuses.Open,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Issues.Add(issue);
        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<IssueDto>.Ok(ToIssueDto(issue));
    }

    public async Task<IReadOnlyList<IssueDto>> ListIssuesAsync(
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = _db.Issues.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(i => i.Status == status.Trim());
        }

        var items = await query.OrderByDescending(i => i.CreatedAt).ToListAsync(cancellationToken);
        return items.Select(ToIssueDto).ToList();
    }

    public async Task<AdminResult<IssueDto>> ResolveIssueAsync(
        Guid issueId,
        Guid adminId,
        ResolveIssueRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!IssueStatuses.Allowed.Contains(request.Status.Trim()) ||
            string.Equals(request.Status.Trim(), IssueStatuses.Open, StringComparison.OrdinalIgnoreCase))
        {
            return AdminResult<IssueDto>.Fail(
                AdminErrorKind.Validation,
                "Status must be 'InReview' or 'Resolved'.");
        }

        var issue = await _db.Issues.FirstOrDefaultAsync(i => i.Id == issueId, cancellationToken);
        if (issue is null)
        {
            return AdminResult<IssueDto>.Fail(AdminErrorKind.NotFound, "Issue not found.");
        }

        var normalizedStatus = IssueStatuses.Allowed.First(
            s => s.Equals(request.Status.Trim(), StringComparison.OrdinalIgnoreCase));
        var now = DateTimeOffset.UtcNow;

        issue.Status = normalizedStatus;
        issue.AdminNotes = request.AdminNotes?.Trim();

        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.ResolveIssue,
            TargetType = "Issue",
            TargetId = issue.Id,
            Reason = issue.AdminNotes ?? normalizedStatus,
            CreatedAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<IssueDto>.Ok(ToIssueDto(issue));
    }

    private static ReportDto ToReportDto(Report r) => new(
        r.Id, r.ReporterId, r.TargetType, r.TargetId, r.Reason, r.Details, r.Status, r.ResolvedByAdminId, r.CreatedAt);

    private static IssueDto ToIssueDto(Issue i) => new(
        i.Id, i.ReporterId, i.Subject, i.Description, i.Status, i.AdminNotes, i.CreatedAt);
}
