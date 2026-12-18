using Hawli.AdminService.Domain;
using Hawli.AdminService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.AdminService.Dashboard;

public sealed class DashboardService
{
    private readonly AdminDbContext _db;

    public DashboardService(AdminDbContext db)
    {
        _db = db;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(int days = 30, CancellationToken cancellationToken = default)
    {
        days = Math.Clamp(days, 1, 365);
        var since = DateTimeOffset.UtcNow.Date.AddDays(-(days - 1));

        var users = await _db.Users.AsNoTracking().ToListAsync(cancellationToken);
        var userStats = new UserStatsDto(
            TotalIndividuals: users.Count(u => u.UserType == "Individual"),
            VerifiedCharities: users.Count(u => u.UserType == "Charity" && u.CharityStatus == "Approved"),
            PendingCharities: users.Count(u => u.UserType == "Charity" && u.CharityStatus == "Pending"),
            RejectedCharities: users.Count(u => u.UserType == "Charity" && u.CharityStatus == "Rejected"),
            BannedUsers: users.Count(u => u.Status == "Banned"));

        var posts = await _db.Posts.AsNoTracking().ToListAsync(cancellationToken);
        var byCategory = posts
            .GroupBy(p => string.IsNullOrWhiteSpace(p.Category) ? "Uncategorized" : p.Category!)
            .Select(g => new CategoryCountDto(g.Key, g.Count()))
            .OrderByDescending(c => c.Count)
            .ToList();

        var postStats = new PostStatsDto(
            TotalPosts: posts.Count,
            ActivePosts: posts.Count(p => p.Status == "Active"),
            CompletedPosts: posts.Count(p => p.Status == "Completed"),
            ClosedPosts: posts.Count(p => p.Status == "Closed"),
            DeletedPosts: posts.Count(p => p.Status == "Deleted"),
            ByCategory: byCategory);

        var succeededDonations = await _db.Donations
            .AsNoTracking()
            .Where(d => d.Status == "Succeeded")
            .ToListAsync(cancellationToken);

        var registered = succeededDonations.Where(d => d.DonorUserId.HasValue).ToList();
        var guests = succeededDonations.Where(d => !d.DonorUserId.HasValue).ToList();

        var dailyVolume = succeededDonations
            .Where(d => d.CreatedAt >= since)
            .GroupBy(d => DateOnly.FromDateTime(d.CreatedAt.UtcDateTime))
            .Select(g => new DailyDonationMetricDto(g.Key, g.Count(), g.Sum(x => x.Amount)))
            .OrderBy(m => m.Date)
            .ToList();

        var donationStats = new DonationStatsDto(
            TotalSucceededCount: succeededDonations.Count,
            TotalSucceededAmount: succeededDonations.Sum(d => d.Amount),
            RegisteredDonorCount: registered.Count,
            RegisteredDonorAmount: registered.Sum(d => d.Amount),
            GuestDonorCount: guests.Count,
            GuestDonorAmount: guests.Sum(d => d.Amount),
            DailyVolume: dailyVolume);

        var reports = await _db.Reports.AsNoTracking().ToListAsync(cancellationToken);
        var issues = await _db.Issues.AsNoTracking().ToListAsync(cancellationToken);

        var moderationStats = new ModerationStatsDto(
            OpenReports: reports.Count(r => r.Status is ReportStatuses.Open or ReportStatuses.InReview),
            ResolvedReports: reports.Count(r => r.Status is ReportStatuses.Resolved or ReportStatuses.Dismissed),
            OpenIssues: issues.Count(i => i.Status is IssueStatuses.Open or IssueStatuses.InReview),
            ResolvedIssues: issues.Count(i => i.Status == IssueStatuses.Resolved));

        return new AdminDashboardDto(userStats, postStats, donationStats, moderationStats);
    }
}
