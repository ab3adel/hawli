using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Hawli.PosterService.Campaigns;
using Hawli.PosterService.Media;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.PosterService.Controllers;

[ApiController]
[Route("api/posts")]
public sealed class PostsController : ControllerBase
{
    private readonly MediaPresignService _mediaPresign;
    private readonly CampaignService _campaignService;
    private readonly IMediaStorageClient _mediaStorage;
    private readonly ILocalMediaStore? _localMediaStore;

    public PostsController(
        MediaPresignService mediaPresign,
        CampaignService campaignService,
        IMediaStorageClient mediaStorage,
        ILocalMediaStore? localMediaStore = null)
    {
        _mediaPresign = mediaPresign;
        _campaignService = campaignService;
        _mediaStorage = mediaStorage;
        _localMediaStore = localMediaStore;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetFeed(
        [FromQuery] string? q,
        [FromQuery] string? sort,
        [FromQuery] Guid? creatorId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _campaignService.GetFeedAsync(q, sort, creatorId, page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet("following")]
    [Authorize]
    public async Task<IActionResult> GetFollowingFeed(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _campaignService.GetFollowingFeedAsync(userId, page, pageSize, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPostById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _campaignService.GetPostByIdAsync(id, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPut("{id:guid}")]
    [Authorize]
    public async Task<IActionResult> UpdatePost(
        Guid id,
        [FromBody] UpdatePostRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var result = await _campaignService.UpdatePostAsync(id, userId, request, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : MapError(result);
    }

    [HttpPost("media/upload-url")]
    [Authorize]
    public IActionResult CreateMediaUploadUrl([FromBody] MediaUploadUrlRequest request)
    {
        if (!TryGetUserId(out var creatorId))
        {
            return Unauthorized();
        }

        var (succeeded, response, error) = _mediaPresign.CreateUploadUrl(creatorId, request);
        return succeeded ? Ok(response) : BadRequest(new { error });
    }

    [HttpPut("media/upload/{**storageKey}")]
    [Authorize]
    [RequestSizeLimit(110_000_000)]
    public async Task<IActionResult> UploadLocalMedia(string storageKey, CancellationToken cancellationToken)
    {
        if (_localMediaStore is null)
        {
            return NotFound(new { error = "Local media uploads are disabled when using cloud object storage." });
        }

        if (!TryGetUserId(out var creatorId))
        {
            return Unauthorized();
        }

        var normalizedKey = storageKey.Replace('\\', '/').TrimStart('/');
        var expectedPrefix = $"posts/{creatorId:D}/";
        if (!normalizedKey.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        if (!MediaPresignService.TryValidateMedia(Request.ContentType, Request.ContentLength, out _, out var maxBytes, out var validationError))
        {
            return BadRequest(new { error = validationError });
        }

        var (succeeded, error) = await _localMediaStore.SaveAsync(normalizedKey, Request.Body, maxBytes, cancellationToken);
        if (!succeeded)
        {
            return BadRequest(new { error });
        }

        return Ok(new
        {
            storageKey = normalizedKey,
            publicUrl = _mediaStorage.BuildPublicUrl(normalizedKey)
        });
    }

    [HttpGet("media/files/{**storageKey}")]
    [HttpHead("media/files/{**storageKey}")]
    [AllowAnonymous]
    public IActionResult GetLocalMediaFile(string storageKey)
    {
        if (_localMediaStore is null)
        {
            return NotFound();
        }

        if (!_localMediaStore.TryGetFile(storageKey, out var fullPath, out var contentType))
        {
            return NotFound();
        }

        return PhysicalFile(fullPath, contentType, enableRangeProcessing: true);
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
