using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.DonatorService.Checkout;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.DonatorService.Controllers;

[ApiController]
public sealed class DonationsController : ControllerBase
{
    private readonly DonationService _donationService;

    public DonationsController(DonationService donationService)
    {
        _donationService = donationService;
    }

    [HttpPost("api/donations/checkout")]
    [AllowAnonymous]
    public async Task<IActionResult> CreateCheckout(
        [FromBody] CreateCheckoutRequest request,
        CancellationToken cancellationToken)
    {
        Guid? userId = TryGetUserId(out var parsedId) ? parsedId : null;
        var result = await _donationService.CreateCheckoutAsync(request, userId, cancellationToken);
        return result.Succeeded
            ? Created($"/api/donations/{result.Value!.DonationId}", result.Value)
            : MapError(result);
    }

    [HttpPost("api/donations/paypal/capture")]
    [AllowAnonymous]
    public async Task<IActionResult> CapturePayPalOrder(
        [FromBody] CapturePayPalOrderRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _donationService.CapturePayPalOrderAsync(request.OrderId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("api/posts/{id:guid}/donations")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPostDonations(Guid id, CancellationToken cancellationToken)
    {
        var donations = await _donationService.GetPublicPostDonationsAsync(id, cancellationToken);
        return Ok(donations);
    }

    [HttpGet("api/donations/me")]
    [Authorize]
    public async Task<IActionResult> GetMyDonations(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var donations = await _donationService.GetMyDonationsAsync(userId, cancellationToken);
        return Ok(donations);
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(sub, out userId);
    }

    private IActionResult MapError<T>(DonatorResult<T> result) => result.ErrorKind switch
    {
        DonatorErrorKind.NotFound => NotFound(new { error = result.ErrorMessage }),
        DonatorErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        DonatorErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
