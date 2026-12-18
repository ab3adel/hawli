using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Domain;
using Hawli.UserService.Payouts;
using Hawli.UserService.Persistence;
using Hawli.UserService.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.UserService.Tests;

public class ProfileAndPayoutTests
{
    private static UserDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new UserDbContext(options);
    }

    [Fact]
    public async Task PublicProfile_ApprovedCharity_ShowsVerifiedBadgeAndFollowerCount()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = charityId,
            Email = "care@charity.org",
            PasswordHash = "hash",
            FullName = "Care Foundation",
            Bio = "Medical relief",
            Role = UserRoles.User,
            UserType = UserTypes.Charity,
            CharityStatus = CharityStatuses.Approved,
            FollowerCount = 42,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.Verified,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new ProfileService(db);
        var result = await service.GetPublicProfileAsync(charityId);

        Assert.True(result.Succeeded);
        Assert.True(result.Value!.IsVerifiedCharity);
        Assert.Equal(42, result.Value.FollowerCount);
        Assert.Null(result.Value.StudyInfo);
    }

    [Fact]
    public async Task UpdateProfile_And_SocialLinks_PersistsValidatedData()
    {
        await using var db = CreateDbContext();
        var userId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = userId,
            Email = "ind@example.com",
            PasswordHash = "hash",
            FullName = "Old Name",
            Role = UserRoles.User,
            UserType = UserTypes.Individual,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = new ProfileService(db);
        var updated = await service.UpdateMyProfileAsync(
            userId,
            new UpdateProfileRequest("Ali Ahmad", "Student & volunteer", "+123456", "ali@contact.org", "B.Sc. Engineering"));

        Assert.True(updated.Succeeded);
        Assert.Equal("Ali Ahmad", updated.Value!.FullName);
        Assert.Equal("B.Sc. Engineering", updated.Value.StudyInfo);

        var socials = await service.UpdateSocialLinksAsync(
            userId,
            new UpdateSocialLinksRequest([
                new SocialLinkDto("linkedin", "https://linkedin.com/in/ali"),
                new SocialLinkDto("Website", "https://ali.example.org")
            ]));

        Assert.True(socials.Succeeded);
        Assert.Equal(2, socials.Value!.Count);
        Assert.Equal("LinkedIn", socials.Value[0].Platform);

        var invalidSocial = await service.UpdateSocialLinksAsync(
            userId,
            new UpdateSocialLinksRequest([new SocialLinkDto("TikTok", "https://tiktok.com/@ali")]));
        Assert.False(invalidSocial.Succeeded);
        Assert.Equal(ProfileErrorKind.Validation, invalidSocial.ErrorKind);
    }

    [Fact]
    public async Task PayoutOnboarding_And_Webhook_TransitionsStatusIdempotently()
    {
        await using var db = CreateDbContext();
        var userId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = userId,
            Email = "creator@example.com",
            PasswordHash = "hash",
            FullName = "Creator",
            Role = UserRoles.User,
            UserType = UserTypes.Individual,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var payoutOptions = Options.Create(new PayoutOptions());
        var payoutService = new PayoutOnboardingService(
            db,
            new SimulatedPayoutGatewayClient(payoutOptions),
            new ProcessedMessageStore());

        var init = await payoutService.InitiateOnboardingAsync(userId);
        Assert.True(init.Succeeded);
        Assert.Equal(PayoutStatuses.Pending, init.Response!.PayoutStatus);
        Assert.StartsWith("acct_", init.Response.PayoutAccountId);

        var webhookEvent = new PayoutOnboardingWebhookPayload(
            Guid.NewGuid(),
            init.Response.PayoutAccountId,
            ChargesEnabled: true,
            PayoutsEnabled: true);

        Assert.True(await payoutService.HandleWebhookAsync(webhookEvent));
        // Duplicate webhook delivery
        Assert.True(await payoutService.HandleWebhookAsync(webhookEvent));

        var user = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.Equal(PayoutStatuses.Verified, user.PayoutStatus);
    }

    [Fact]
    public void HmacSignatureVerifier_ValidatesSignedPayload()
    {
        var verifier = new HmacSignatureVerifier(Options.Create(new PayoutOptions { WebhookSecret = "test-secret" }));
        const string payload = "{\"payoutAccountId\":\"acct_123\",\"chargesEnabled\":true,\"payoutsEnabled\":true}";
        var sig = verifier.ComputeSignature(payload);

        Assert.True(verifier.Verify(payload, sig));
        Assert.False(verifier.Verify(payload, "invalid-signature"));
    }
}
