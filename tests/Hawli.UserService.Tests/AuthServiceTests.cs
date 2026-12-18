using System.IdentityModel.Tokens.Jwt;
using Hawli.UserService.Auth;
using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.UserService.Tests;

public class AuthServiceTests
{
    private static UserDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new UserDbContext(options);
    }

    private static AuthService CreateService(UserDbContext db)
    {
        var jwtOptions = Options.Create(new JwtOptions());
        var generator = new JwtTokenGenerator(jwtOptions);
        return new AuthService(db, generator, jwtOptions);
    }

    [Fact]
    public async Task Register_Individual_IsActiveImmediately_WithExpectedJwtClaims()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var result = await service.RegisterAsync(new RegisterRequest(
            "Ali@Example.com",
            "StrongPass123!",
            "Ali Hasan",
            UserTypes.Individual,
            StudyInfo: "Computer Science"));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Response);
        Assert.Equal("ali@example.com", result.Response.User.Email);
        Assert.Equal(UserTypes.Individual, result.Response.User.UserType);
        Assert.Null(result.Response.User.CharityStatus);
        Assert.Equal(UserStatuses.Active, result.Response.User.Status);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.Response.AccessToken);
        Assert.Equal(result.Response.User.Id.ToString("D"), jwt.Subject);
        Assert.Equal(UserRoles.User, jwt.Claims.First(c => c.Type == "role").Value);
        Assert.Equal(UserTypes.Individual, jwt.Claims.First(c => c.Type == "user_type").Value);
    }

    [Fact]
    public async Task Register_Charity_StartsInPendingStatus()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var result = await service.RegisterAsync(new RegisterRequest(
            "hope@charity.org",
            "StrongPass123!",
            "Hope Foundation",
            UserTypes.Charity,
            StudyInfo: "IgnoredForCharity"));

        Assert.True(result.Succeeded);
        Assert.Equal(UserTypes.Charity, result.Response!.User.UserType);
        Assert.Equal(CharityStatuses.Pending, result.Response.User.CharityStatus);

        var savedUser = await db.Users.SingleAsync();
        Assert.Null(savedUser.StudyInfo);
    }

    [Fact]
    public async Task Register_DuplicateEmail_ReturnsConflict()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        await service.RegisterAsync(new RegisterRequest("dup@example.com", "StrongPass123!", "First", UserTypes.Individual));
        var second = await service.RegisterAsync(new RegisterRequest("DUP@example.com", "StrongPass123!", "Second", UserTypes.Individual));

        Assert.False(second.Succeeded);
        Assert.Equal(AuthErrorKind.Conflict, second.ErrorKind);
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndRejectsReusedToken()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        var reg = await service.RegisterAsync(new RegisterRequest("rot@example.com", "StrongPass123!", "Rotator", UserTypes.Individual));
        var firstRefresh = reg.Response!.RefreshToken;

        var refreshed = await service.RefreshAsync(new RefreshTokenRequest(firstRefresh));
        Assert.True(refreshed.Succeeded);
        Assert.NotEqual(firstRefresh, refreshed.Response!.RefreshToken);

        var reused = await service.RefreshAsync(new RefreshTokenRequest(firstRefresh));
        Assert.False(reused.Succeeded);
        Assert.Equal(AuthErrorKind.Unauthorized, reused.ErrorKind);
    }

    [Fact]
    public async Task Login_BannedUser_ReturnsForbidden()
    {
        await using var db = CreateDbContext();
        var service = CreateService(db);

        await service.RegisterAsync(new RegisterRequest("banned@example.com", "StrongPass123!", "Banned User", UserTypes.Individual));
        var user = await db.Users.SingleAsync();
        user.Status = UserStatuses.Banned;
        await db.SaveChangesAsync();

        var login = await service.LoginAsync(new LoginRequest("banned@example.com", "StrongPass123!"));

        Assert.False(login.Succeeded);
        Assert.Equal(AuthErrorKind.Forbidden, login.ErrorKind);
    }
}
