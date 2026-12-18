using System.ComponentModel.DataAnnotations;

namespace Hawli.AdminService.ReportsAndIssues;

public sealed record CreateReportRequest(
    [Required] string TargetType,
    [Required] Guid TargetId,
    [Required, MaxLength(200)] string Reason,
    [MaxLength(2000)] string? Details = null);

public sealed record ResolveReportRequest(
    [Required] string Status,
    [MaxLength(1000)] string? ResolutionNotes = null);

public sealed record ReportDto(
    Guid Id,
    Guid ReporterId,
    string TargetType,
    Guid TargetId,
    string Reason,
    string? Details,
    string Status,
    Guid? ResolvedByAdminId,
    DateTimeOffset CreatedAt);

public sealed record CreateIssueRequest(
    [Required, MaxLength(200)] string Subject,
    [Required, MaxLength(5000)] string Description);

public sealed record ResolveIssueRequest(
    [Required] string Status,
    [MaxLength(2000)] string? AdminNotes = null);

public sealed record IssueDto(
    Guid Id,
    Guid ReporterId,
    string Subject,
    string Description,
    string Status,
    string? AdminNotes,
    DateTimeOffset CreatedAt);
