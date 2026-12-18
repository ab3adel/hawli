using System.Security.Claims;
using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Hawli.NotificationService.Controllers;
using Hawli.NotificationService.Domain;
using Hawli.NotificationService.Email;
using Hawli.NotificationService.Messaging;
using Hawli.NotificationService.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.NotificationService.Tests;

public class NotificationEventsTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed class FakeEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];

        public Task SendEmailAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
        {
            Sent.Add((toEmail, subject, body));
            return Task.CompletedTask;
        }
    }

    private static NotificationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<NotificationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new NotificationDbContext(options);
    }

    [Fact]
    public async Task PostCreated_ByCharity_FansOutToFollowers_AndIsIdempotent()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        var follower1 = Guid.NewGuid();
        var follower2 = Guid.NewGuid();

        db.Users.Add(new NotificationUserReadModel { Id = charityId, Email = "hope@charity.org", FullName = "Hope Charity" });
        db.CharityFollowers.AddRange(
            new CharityFollowerReadModel { FollowerUserId = follower1, CharityUserId = charityId },
            new CharityFollowerReadModel { FollowerUserId = follower2, CharityUserId = charityId });
        await db.SaveChangesAsync();

        var emailSender = new FakeEmailSender();
        var handler = new NotificationEventsHandler(
            db,
            new ProcessedMessageStore(),
            emailSender,
            NullLogger<NotificationEventsHandler>.Instance);

        var evt = new PostCreatedEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            charityId,
            "Charity",
            "Winter Relief",
            DateTimeOffset.UtcNow);

        var payload = JsonSerializer.SerializeToElement(evt, JsonOptions);
        await handler.HandleAsync(payload, evt.MessageId, HawliTopology.RoutingKeys.PostCreated, CancellationToken.None);
        // Duplicate delivery
        await handler.HandleAsync(payload, evt.MessageId, HawliTopology.RoutingKeys.PostCreated, CancellationToken.None);

        var notifications = await db.Notifications.ToListAsync();
        Assert.Equal(3, notifications.Count); // 1 for charity + 2 for followers
        Assert.Single(notifications, n => n.UserId == charityId);
        Assert.Single(notifications, n => n.UserId == follower1 && n.Title.Contains("Hope Charity"));
        Assert.Single(notifications, n => n.UserId == follower2 && n.Title.Contains("Hope Charity"));
    }

    [Fact]
    public async Task CharityApproved_DonationSucceeded_And_MarkRead_WorkCorrectly()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        var donorId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        db.Users.Add(new NotificationUserReadModel { Id = charityId, Email = "care@charity.org", FullName = "Care Charity" });
        db.Posts.Add(new NotificationPostReadModel { Id = postId, CreatorId = charityId, Title = "Food Drive" });
        await db.SaveChangesAsync();

        var emailSender = new FakeEmailSender();
        var handler = new NotificationEventsHandler(
            db,
            new ProcessedMessageStore(),
            emailSender,
            NullLogger<NotificationEventsHandler>.Instance);

        var appEvt = new CharityApprovedEvent(Guid.NewGuid(), charityId, Guid.NewGuid(), DateTimeOffset.UtcNow);
        await handler.HandleAsync(
            JsonSerializer.SerializeToElement(appEvt, JsonOptions),
            appEvt.MessageId,
            HawliTopology.RoutingKeys.CharityApproved,
            CancellationToken.None);

        Assert.Single(emailSender.Sent);

        var donEvt = new DonationSucceededEvent(
            Guid.NewGuid(),
            Guid.NewGuid(),
            postId,
            donorId,
            100m,
            "USD",
            "NameOnly",
            "Ali",
            null,
            DateTimeOffset.UtcNow);
        await handler.HandleAsync(
            JsonSerializer.SerializeToElement(donEvt, JsonOptions),
            donEvt.MessageId,
            HawliTopology.RoutingKeys.DonationSucceeded,
            CancellationToken.None);

        var controller = new NotificationsController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, donorId.ToString("D"))], "test"))
                }
            }
        };

        var pageRes = Assert.IsType<OkObjectResult>(await controller.GetMyNotifications());
        var page = Assert.IsType<NotificationsPageDto>(pageRes.Value);
        Assert.Equal(1, page.UnreadCount);
        var notif = Assert.Single(page.Items);

        var readRes = Assert.IsType<OkObjectResult>(await controller.MarkAsRead(notif.Id, CancellationToken.None));
        var updated = Assert.IsType<NotificationDto>(readRes.Value);
        Assert.True(updated.IsRead);
    }
}
