using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.ApiGateway.Ingestion;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Hawli.ApiGateway.Controllers;

[ApiController]
[Route("api/posts")]
public sealed class PostIngestionController : ControllerBase
{
    private readonly IMessagePublisher _publisher;

    public PostIngestionController(IMessagePublisher publisher)
    {
        _publisher = publisher;
    }

    [HttpPost]
    [Authorize(Policy = "UserOrAdmin")]
    [EnableRateLimiting("standard")]
    public IActionResult EnqueuePost([FromBody] SubmitPostRequest request)
    {
        var sub = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(sub, out var creatorId))
        {
            return Unauthorized();
        }

        var userType = User.FindFirstValue("user_type");
        var charityStatus = User.FindFirstValue("charity_status");
        if (string.Equals(userType, "Charity", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(charityStatus, "Approved", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { error = "Charity account must be Approved before publishing cases." });
        }

        if (request.Deadline.HasValue && request.Deadline.Value <= DateTimeOffset.UtcNow)
        {
            return BadRequest(new { error = "Deadline must be in the future." });
        }

        if (!string.IsNullOrWhiteSpace(request.PaypalLink))
        {
            if (!Uri.TryCreate(request.PaypalLink.Trim(), UriKind.Absolute, out var paypalUri) ||
                (paypalUri.Scheme != Uri.UriSchemeHttp && paypalUri.Scheme != Uri.UriSchemeHttps))
            {
                return BadRequest(new { error = "PaypalLink must be a valid HTTP/HTTPS URL." });
            }
        }

        var submissionId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "USD" : request.Currency.Trim().ToUpperInvariant();

        var command = new CreatePostCommand(
            messageId,
            submissionId,
            creatorId,
            request.Title?.Trim(),
            request.Story.Trim(),
            request.GoalAmount,
            currency,
            request.Deadline,
            request.MediaItems ?? [],
            DateTimeOffset.UtcNow,
            string.IsNullOrWhiteSpace(request.PaypalLink) ? null : request.PaypalLink.Trim(),
            string.IsNullOrWhiteSpace(request.BankIban) ? null : request.BankIban.Replace(" ", "").Trim().ToUpperInvariant(),
            string.IsNullOrWhiteSpace(request.BankDetails) ? null : request.BankDetails.Trim());

        _publisher.Publish(
            HawliTopology.Exchanges.Commands,
            HawliTopology.RoutingKeys.PostCreate,
            command,
            messageId);

        return Accepted(new SubmitPostResponse(submissionId, "Queued"));
    }
}
