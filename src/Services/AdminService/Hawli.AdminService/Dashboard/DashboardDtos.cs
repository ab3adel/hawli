namespace Hawli.AdminService.Dashboard;

public sealed record UserStatsDto(
    int TotalIndividuals,
    int VerifiedCharities,
    int PendingCharities,
    int RejectedCharities,
    int BannedUsers);

public sealed record CategoryCountDto(string Category, int Count);

public sealed record PostStatsDto(
    int TotalPosts,
    int ActivePosts,
    int CompletedPosts,
    int ClosedPosts,
    int DeletedPosts,
    IReadOnlyList<CategoryCountDto> ByCategory);

public sealed record DailyDonationMetricDto(
    DateOnly Date,
    int Count,
    decimal Amount);

public sealed record DonationStatsDto(
    int TotalSucceededCount,
    decimal TotalSucceededAmount,
    int RegisteredDonorCount,
    decimal RegisteredDonorAmount,
    int GuestDonorCount,
    decimal GuestDonorAmount,
    IReadOnlyList<DailyDonationMetricDto> DailyVolume);

public sealed record ModerationStatsDto(
    int OpenReports,
    int ResolvedReports,
    int OpenIssues,
    int ResolvedIssues);

public sealed record AdminDashboardDto(
    UserStatsDto Users,
    PostStatsDto Posts,
    DonationStatsDto Donations,
    ModerationStatsDto Moderation);
