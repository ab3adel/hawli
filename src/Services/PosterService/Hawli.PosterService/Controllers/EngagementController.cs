using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.PosterService.Campaigns;
using Hawli.PosterService.Engagement;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.PosterService.Controllers;

[ApiController]
public sealed class EngagementController : ControllerBase
{
    private readonly EngagementService _engagement;

    public EngagementController(EngagementService engagement)
    {
        _engagement = engagement;
    }

    [HttpGet("api/posts/{id:guid}/comments")]
    [AllowAnonymous]
    public async Task<IActionResult> GetComments(Guid id, CancellationToken cancellationToken)
    {
        var result = await _engagement.GetCommentsAsync(id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("api/posts/{id:guid}/comments")]
    [Authorize]
    public async Task<IActionResult> AddComment(
        Guid id,
        [FromBody] CreateCommentRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _engagement.AddCommentAsync(id, userId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/posts/{id}/comments/{result.Value!.Id}", result.Value)
            : MapError(result);
    }

    [HttpDelete("api/comments/{id:guid}")]
    [Authorize]
    public async Task<IActionResult> DeleteComment(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var result = await _engagement.DeleteCommentAsync(id, userId, isAdmin, cancellationToken);
        return result.Succeeded ? NoContent() : MapError(result);
    }

    [HttpPost("api/posts/{id:guid}/share")]
    [Authorize]
    public async Task<IActionResult> SharePost(
        Guid id,
        [FromBody] SharePostRequest? request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _engagement.SharePostAsync(id, userId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    private IActionResult MapError<T>(CampaignResult<T> result) => result.ErrorKind switch
    {
        CampaignErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        CampaignErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        CampaignErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
