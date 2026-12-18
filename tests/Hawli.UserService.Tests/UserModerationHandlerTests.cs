using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Auth;
using Hawli.UserService.Domain;
using Hawli.UserService.Messaging;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.UserService.Tests;

public class UserModerationHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task HandleAsync_UserBanned_MarksBanned_RevokesTokens_AndIsIdempotent()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new UserDbContext(options);

        var jwtOptions = Options.Create(new JwtOptions());
        var authService = new AuthService(db, new JwtTokenGenerator(jwtOptions), jwtOptions);
        var reg = await authService.RegisterAsync(new RegisterRequest("target@example.com", "StrongPass123!", "Target", UserTypes.Individual));
        var userId = reg.Response!.User.Id;
        var refreshToken = reg.Response.RefreshToken;

        var handler = new UserModerationHandler(db, new ProcessedMessageStore(), NullLogger<UserModerationHandler>.Instance);
        var banEvent = new UserBannedEvent(Guid.NewGuid(), userId, Guid.NewGuid(), "Fraud", DateTimeOffset.UtcNow);
        var payload = JsonSerializer.SerializeToElement(banEvent, JsonOptions);

        await handler.HandleAsync(payload, banEvent.MessageId, HawliTopology.RoutingKeys.UserBanned, CancellationToken.None);
        // Duplicate delivery must be ignored without error
        await handler.HandleAsync(payload, banEvent.MessageId, HawliTopology.RoutingKeys.UserBanned, CancellationToken.None);

        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal(UserStatuses.Banned, user.Status);
        Assert.All(await db.RefreshTokens.Where(t => t.UserId == userId).ToListAsync(), t => Assert.NotNull(t.RevokedAt));

        var refreshAttempt = await authService.RefreshAsync(new RefreshTokenRequest(refreshToken));
        Assert.False(refreshAttempt.Succeeded);
        Assert.Equal(AuthErrorKind.Unauthorized, refreshAttempt.ErrorKind);
    }

    [Fact]
    public async Task HandleAsync_UserUnbanned_RestoresActiveStatus()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new UserDbContext(options);

        var userId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = userId,
            Email = "unban@example.com",
            PasswordHash = "hash",
            FullName = "Unban User",
            Role = UserRoles.User,
            UserType = UserTypes.Individual,
            Status = UserStatuses.Banned,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var handler = new UserModerationHandler(db, new ProcessedMessageStore(), NullLogger<UserModerationHandler>.Instance);
        var unbanEvent = new UserUnbannedEvent(Guid.NewGuid(), userId, Guid.NewGuid(), DateTimeOffset.UtcNow);
        var payload = JsonSerializer.SerializeToElement(unbanEvent, JsonOptions);

        await handler.HandleAsync(payload, unbanEvent.MessageId, HawliTopology.RoutingKeys.UserUnbanned, CancellationToken.None);

        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal(UserStatuses.Active, user.Status);
    }
}
