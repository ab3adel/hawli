using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.UserService.Payouts;
using Hawli.UserService.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.UserService.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UsersController : ControllerBase
{
    private readonly ProfileService _profileService;
    private readonly PayoutOnboardingService _payoutService;

    public UsersController(ProfileService profileService, PayoutOnboardingService payoutService)
    {
        _profileService = profileService;
        _payoutService = payoutService;
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublicProfile(Guid id, CancellationToken cancellationToken)
    {
        var result = await _profileService.GetPublicProfileAsync(id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapProfileError(result);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetMyProfile(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _profileService.GetMyProfileAsync(userId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapProfileError(result);
    }

    [HttpPut("me")]
    [Authorize]
    public async Task<IActionResult> UpdateMyProfile([FromBody] UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _profileService.UpdateMyProfileAsync(userId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapProfileError(result);
    }

    [HttpPut("me/socials")]
    [Authorize]
    public async Task<IActionResult> UpdateSocialLinks([FromBody] UpdateSocialLinksRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _profileService.UpdateSocialLinksAsync(userId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapProfileError(result);
    }

    [HttpPost("me/payout-onboarding")]
    [Authorize]
    public async Task<IActionResult> InitiatePayoutOnboarding(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (succeeded, response, error) = await _payoutService.InitiateOnboardingAsync(userId, cancellationToken);
        if (!succeeded)
        {
            return error?.Contains("Banned", StringComparison.OrdinalIgnoreCase) == true
                ? StatusCode(StatusCodes.Status403Forbidden, new { error })
                : NotFound(new { error });
        }

        return Ok(response);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    private IActionResult MapProfileError<T>(ProfileResult<T> result) => result.ErrorKind switch
    {
        ProfileErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        ProfileErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        ProfileErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
