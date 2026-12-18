using System.ComponentModel.DataAnnotations;

namespace Hawli.UserService.Auth;

public sealed record RegisterRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password,
    [Required, MaxLength(200)] string FullName,
    [Required] string UserType,
    string? Bio = null,
    string? ContactPhone = null,
    string? ContactEmail = null,
    string? StudyInfo = null);

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public sealed record RefreshTokenRequest(
    [Required] string RefreshToken);

public sealed record AuthUserDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    string UserType,
    string? CharityStatus,
    string Status);

public sealed record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    AuthUserDto User);
