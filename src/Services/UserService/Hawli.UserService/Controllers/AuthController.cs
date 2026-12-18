using Hawli.UserService.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Hawli.UserService.Controllers;

[ApiController]
[Route("api/auth")]
[AllowAnonymous]
public sealed class AuthController : ControllerBase
{
    private readonly AuthService _authService;

    public AuthController(AuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await _authService.RegisterAsync(request, cancellationToken);
        return result.Succeeded
            ? Created($"/api/users/{result.Response!.User.Id}", result.Response)
            : MapError(result);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await _authService.LoginAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result.Response) : MapError(result);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var result = await _authService.RefreshAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result.Response) : MapError(result);
    }

    private IActionResult MapError(AuthResult result) => result.ErrorKind switch
    {
        AuthErrorKind.Validation => BadRequest(new { error = result.ErrorMessage }),
        AuthErrorKind.Conflict => Conflict(new { error = result.ErrorMessage }),
        AuthErrorKind.Unauthorized => Unauthorized(new { error = result.ErrorMessage }),
        AuthErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
        _ => BadRequest(new { error = result.ErrorMessage })
    };
}
