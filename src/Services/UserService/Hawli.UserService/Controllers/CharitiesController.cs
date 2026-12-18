using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.UserService.Charities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.UserService.Controllers;

[ApiController]
[Route("api/charities")]
public sealed class CharitiesController : ControllerBase
{
    private readonly CharityService _charityService;

    public CharitiesController(CharityService charityService)
    {
        _charityService = charityService;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> ListApprovedCharities(CancellationToken cancellationToken)
    {
        var charities = await _charityService.ListApprovedCharitiesAsync(cancellationToken);
        return Ok(charities);
    }

    [HttpGet("following")]
    [Authorize]
    public async Task<IActionResult> GetFollowedCharities(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.GetFollowedCharitiesAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("me/documents")]
    [Authorize]
    public async Task<IActionResult> GetMyDocuments(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.GetMyDocumentsAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("me/documents/upload-url")]
    [Authorize]
    public async Task<IActionResult> CreateDocumentUploadUrl(
        [FromBody] DocumentUploadUrlRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.CreateDocumentUploadUrlAsync(userId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("me/documents")]
    [Authorize]
    public async Task<IActionResult> SubmitDocument(
        [FromBody] SubmitCharityDocumentRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.SubmitDocumentAsync(userId, request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/charities/me/documents/{result.Value!.Id}", result.Value)
            : MapError(result);
    }

    [HttpPost("{id:guid}/follow")]
    [Authorize]
    public async Task<IActionResult> FollowCharity(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.FollowCharityAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(new { followed = true }) : MapError(result);
    }

    [HttpDelete("{id:guid}/follow")]
    [Authorize]
    public async Task<IActionResult> UnfollowCharity(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _charityService.UnfollowCharityAsync(userId, id, cancellationToken);
        return result.Succeeded ? Ok(new { followed = false }) : MapError(result);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    private IActionResult MapError<T>(CharityResult<T> result) => result.ErrorKind switch
    {
        CharityErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        CharityErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        CharityErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
