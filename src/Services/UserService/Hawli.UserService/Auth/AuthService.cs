using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.UserService.Auth;

public enum AuthErrorKind
{
    Validation,
    Conflict,
    Unauthorized,
    Forbidden
}

public sealed record AuthResult(bool Succeeded, AuthResponse? Response, AuthErrorKind? ErrorKind, string? ErrorMessage)
{
    public static AuthResult Ok(AuthResponse response) => new(true, response, null, null);
    public static AuthResult Fail(AuthErrorKind kind, string message) => new(false, null, kind, message);
}

public sealed class AuthService
{
    private readonly UserDbContext _db;
    private readonly IJwtTokenGenerator _tokenGenerator;
    private readonly JwtOptions _jwtOptions;

    public AuthService(UserDbContext db, IJwtTokenGenerator tokenGenerator, IOptions<JwtOptions> jwtOptions)
    {
        _db = db;
        _tokenGenerator = tokenGenerator;
        _jwtOptions = jwtOptions.Value;
    }

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        if (request.UserType is not (UserTypes.Individual or UserTypes.Charity))
        {
            return AuthResult.Fail(AuthErrorKind.Validation, "UserType must be 'Individual' or 'Charity'.");
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var exists = await _db.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);
        if (exists)
        {
            return AuthResult.Fail(AuthErrorKind.Conflict, "An account with this email already exists.");
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            FullName = request.FullName.Trim(),
            Bio = request.Bio?.Trim(),
            ContactPhone = request.ContactPhone?.Trim(),
            ContactEmail = request.ContactEmail?.Trim(),
            StudyInfo = request.UserType == UserTypes.Individual ? request.StudyInfo?.Trim() : null,
            Role = UserRoles.User,
            UserType = request.UserType,
            CharityStatus = request.UserType == UserTypes.Charity ? CharityStatuses.Pending : null,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Users.Add(user);
        var response = IssueSessionTokens(user);
        await _db.SaveChangesAsync(cancellationToken);

        return AuthResult.Ok(response);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return AuthResult.Fail(AuthErrorKind.Unauthorized, "Invalid email or password.");
        }

        if (user.Status == UserStatuses.Banned)
        {
            return AuthResult.Fail(AuthErrorKind.Forbidden, "Account is banned.");
        }

        var response = IssueSessionTokens(user);
        await _db.SaveChangesAsync(cancellationToken);

        return AuthResult.Ok(response);
    }

    public async Task<AuthResult> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var tokenHash = _tokenGenerator.HashRefreshToken(request.RefreshToken);

        var existing = await _db.RefreshTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

        if (existing is null || existing.RevokedAt is not null || existing.ExpiresAt <= now)
        {
            return AuthResult.Fail(AuthErrorKind.Unauthorized, "Invalid or expired refresh token.");
        }

        if (existing.User.Status == UserStatuses.Banned)
        {
            await RevokeAllActiveTokensAsync(existing.UserId, now, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            return AuthResult.Fail(AuthErrorKind.Forbidden, "Account is banned.");
        }

        var response = IssueSessionTokens(existing.User, out var newTokenId);
        existing.RevokedAt = now;
        existing.ReplacedByTokenId = newTokenId;

        await _db.SaveChangesAsync(cancellationToken);
        return AuthResult.Ok(response);
    }

    private AuthResponse IssueSessionTokens(User user) => IssueSessionTokens(user, out _);

    private AuthResponse IssueSessionTokens(User user, out Guid refreshTokenId)
    {
        var now = DateTimeOffset.UtcNow;
        var (accessToken, expiresAt) = _tokenGenerator.GenerateAccessToken(user);
        var rawRefreshToken = _tokenGenerator.GenerateRefreshToken();

        refreshTokenId = Guid.NewGuid();
        _db.RefreshTokens.Add(new UserRefreshToken
        {
            Id = refreshTokenId,
            UserId = user.Id,
            TokenHash = _tokenGenerator.HashRefreshToken(rawRefreshToken),
            CreatedAt = now,
            ExpiresAt = now.AddDays(_jwtOptions.RefreshTokenDays)
        });

        var userDto = new AuthUserDto(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.UserType,
            user.CharityStatus,
            user.Status);

        return new AuthResponse(accessToken, rawRefreshToken, expiresAt, userDto);
    }

    private async Task RevokeAllActiveTokensAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
        }
    }
}
