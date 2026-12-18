using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.AdminService.Moderation;
using Hawli.AdminService.ReportsAndIssues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.AdminService.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin")]
public sealed class AdminModerationController : ControllerBase
{
    private readonly ModerationService _moderation;

    public AdminModerationController(ModerationService moderation)
    {
        _moderation = moderation;
    }

    [HttpGet("charities/pending")]
    public async Task<IActionResult> GetPendingCharities(CancellationToken cancellationToken)
    {
        var pending = await _moderation.GetPendingCharitiesAsync(cancellationToken);
        return Ok(pending);
    }

    [HttpPost("charities/{id:guid}/approve")]
    public async Task<IActionResult> ApproveCharity(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _moderation.ApproveCharityAsync(id, adminId, cancellationToken);
        return result.Succeeded ? Ok(new { status = "approved" }) : MapError(result);
    }

    [HttpPost("charities/{id:guid}/reject")]
    public async Task<IActionResult> RejectCharity(
        Guid id,
        [FromBody] ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _moderation.RejectCharityAsync(id, adminId, request.Reason, cancellationToken);
        return result.Succeeded ? Ok(new { status = "rejected" }) : MapError(result);
    }

    [HttpDelete("posts/{id:guid}")]
    public async Task<IActionResult> DeletePost(
        Guid id,
        [FromQuery] string? reason,
        [FromBody] ModerationReasonRequest? body,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var resolvedReason = body?.Reason ?? reason ?? string.Empty;
        var result = await _moderation.DeletePostAsync(id, adminId, resolvedReason, cancellationToken);
        return result.Succeeded ? NoContent() : MapError(result);
    }

    [HttpDelete("comments/{id:guid}")]
    public async Task<IActionResult> DeleteComment(
        Guid id,
        [FromQuery] string? reason,
        [FromBody] ModerationReasonRequest? body,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var resolvedReason = body?.Reason ?? reason ?? string.Empty;
        var result = await _moderation.DeleteCommentAsync(id, adminId, resolvedReason, cancellationToken);
        return result.Succeeded ? NoContent() : MapError(result);
    }

    [HttpPost("users/{id:guid}/ban")]
    public async Task<IActionResult> BanUser(
        Guid id,
        [FromBody] ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _moderation.BanUserAsync(id, adminId, request.Reason, cancellationToken);
        return result.Succeeded ? Ok(new { status = "banned" }) : MapError(result);
    }

    [HttpPost("users/{id:guid}/unban")]
    public async Task<IActionResult> UnbanUser(
        Guid id,
        [FromBody] ModerationReasonRequest? request,
        CancellationToken cancellationToken)
    {
        if (!TryGetAdminId(out var adminId))
        {
            return Unauthorized();
        }

        var result = await _moderation.UnbanUserAsync(id, adminId, request?.Reason, cancellationToken);
        return result.Succeeded ? Ok(new { status = "unbanned" }) : MapError(result);
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int take = 50, CancellationToken cancellationToken = default)
    {
        var logs = await _moderation.GetAuditLogsAsync(take, cancellationToken);
        return Ok(logs);
    }

    private bool TryGetAdminId(out Guid adminId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out adminId);
    }

    private IActionResult MapError<T>(AdminResult<T> result) => result.ErrorKind switch
    {
        AdminErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        AdminErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
