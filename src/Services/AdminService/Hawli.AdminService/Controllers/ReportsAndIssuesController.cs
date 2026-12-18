using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.AdminService.ReportsAndIssues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.AdminService.Controllers;

[ApiController]
public sealed class ReportsAndIssuesController : ControllerBase
{
    private readonly ReportIssueService _service;

    public ReportsAndIssuesController(ReportIssueService service)
    {
        _service = service;
    }

    [HttpPost("api/reports")]
    [Authorize]
    public async Task<IActionResult> CreateReport([FromBody] CreateReportRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var reporterId))
        {
            return Unauthorized();
        }

        var result = await _service.CreateReportAsync(reporterId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/admin/reports/{result.Value!.Id}", result.Value)
            : MapError(result);
    }

    [HttpGet("api/admin/reports")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ListReports(
        [FromQuery] string? status,
        [FromQuery] string? targetType,
        CancellationToken cancellationToken)
    {
        var reports = await _service.ListReportsAsync(status, targetType, cancellationToken);
        return Ok(reports);
    }

    [HttpPost("api/admin/reports/{id:guid}/resolve")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResolveReport(
        Guid id,
        [FromBody] ResolveReportRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _service.ResolveReportAsync(id, adminId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("api/issues")]
    [Authorize]
    public async Task<IActionResult> CreateIssue([FromBody] CreateIssueRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var reporterId))
        {
            return Unauthorized();
        }

        var result = await _service.CreateIssueAsync(reporterId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/admin/issues/{result.Value!.Id}", result.Value)
            : MapError(result);
    }

    [HttpGet("api/admin/issues")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ListIssues([FromQuery] string? status, CancellationToken cancellationToken)
    {
        var issues = await _service.ListIssuesAsync(status, cancellationToken);
        return Ok(issues);
    }

    [HttpPost("api/admin/issues/{id:guid}/resolve")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ResolveIssue(
        Guid id,
        [FromBody] ResolveIssueRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _service.ResolveIssueAsync(id, adminId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    private IActionResult MapError<T>(AdminResult<T> result) => result.ErrorKind switch
    {
        AdminErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        AdminErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
