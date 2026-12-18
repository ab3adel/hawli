using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Charities;
using Hawli.UserService.Domain;
using Hawli.UserService.Messaging;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.UserService.Tests;

public class CharityAndAffiliationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static UserDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new UserDbContext(options);
    }

    private static CharityService CreateCharityService(UserDbContext db) =>
        new(db, new MinioPrivateStorageClient(Options.Create(new StorageOptions())));

    [Fact]
    public async Task CharityDocuments_UploadUrl_Submit_Reject_And_Resubmit_Workflow()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        db.Users.Add(new User
        {
            Id = charityId,
            Email = "aid@charity.org",
            PasswordHash = "hash",
            FullName = "Aid Org",
            Role = UserRoles.User,
            UserType = UserTypes.Charity,
            CharityStatus = CharityStatuses.Pending,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var service = CreateCharityService(db);

        var urlRes = await service.CreateDocumentUploadUrlAsync(
            charityId,
            new DocumentUploadUrlRequest("license.pdf", "application/pdf"));
        Assert.True(urlRes.Succeeded);
        Assert.Contains("hawli-charity-docs", urlRes.Value!.UploadUrl);
        Assert.StartsWith($"charities/{charityId:D}/", urlRes.Value.StorageKey);

        var badMime = await service.CreateDocumentUploadUrlAsync(
            charityId,
            new DocumentUploadUrlRequest("script.exe", "application/octet-stream"));
        Assert.False(badMime.Succeeded);
        Assert.Equal(CharityErrorKind.Validation, badMime.ErrorKind);

        var submitRes = await service.SubmitDocumentAsync(
            charityId,
            new SubmitCharityDocumentRequest(CharityDocumentTypes.Registration, urlRes.Value.StorageKey));
        Assert.True(submitRes.Succeeded);
        Assert.Equal(CharityDocumentStatuses.Pending, submitRes.Value!.Status);

        // Admin rejects charity
        var modHandler = new UserModerationHandler(db, new ProcessedMessageStore(), NullLogger<UserModerationHandler>.Instance);
        var rejEvt = new CharityRejectedEvent(Guid.NewGuid(), charityId, Guid.NewGuid(), "Blurry scan", DateTimeOffset.UtcNow);
        await modHandler.HandleAsync(
            JsonSerializer.SerializeToElement(rejEvt, JsonOptions),
            rejEvt.MessageId,
            HawliTopology.RoutingKeys.CharityRejected,
            CancellationToken.None);

        var rejectedUser = await db.Users.SingleAsync(u => u.Id == charityId);
        Assert.Equal(CharityStatuses.Rejected, rejectedUser.CharityStatus);
        var rejectedDoc = await db.CharityDocuments.SingleAsync();
        Assert.Equal(CharityDocumentStatuses.Rejected, rejectedDoc.Status);
        Assert.Equal("Blurry scan", rejectedDoc.RejectionReason);

        // Charity resubmits new document -> charity_status resets to Pending
        var urlRes2 = await service.CreateDocumentUploadUrlAsync(
            charityId,
            new DocumentUploadUrlRequest("clear-license.png", "image/png"));
        var resubmit = await service.SubmitDocumentAsync(
            charityId,
            new SubmitCharityDocumentRequest(CharityDocumentTypes.Authorization, urlRes2.Value!.StorageKey));
        Assert.True(resubmit.Succeeded);

        var resubmittedUser = await db.Users.SingleAsync(u => u.Id == charityId);
        Assert.Equal(CharityStatuses.Pending, resubmittedUser.CharityStatus);

        // Admin approves charity
        var appEvt = new CharityApprovedEvent(Guid.NewGuid(), charityId, Guid.NewGuid(), DateTimeOffset.UtcNow);
        await modHandler.HandleAsync(
            JsonSerializer.SerializeToElement(appEvt, JsonOptions),
            appEvt.MessageId,
            HawliTopology.RoutingKeys.CharityApproved,
            CancellationToken.None);

        var approvedUser = await db.Users.SingleAsync(u => u.Id == charityId);
        Assert.Equal(CharityStatuses.Approved, approvedUser.CharityStatus);
    }

    [Fact]
    public async Task FollowAndUnfollow_OnlyIndividualCanFollowApprovedCharity()
    {
        await using var db = CreateDbContext();
        var indivId = Guid.NewGuid();
        var approvedCharityId = Guid.NewGuid();
        var pendingCharityId = Guid.NewGuid();

        db.Users.AddRange(
            new User
            {
                Id = indivId,
                Email = "indiv@example.com",
                PasswordHash = "hash",
                FullName = "Indiv",
                Role = UserRoles.User,
                UserType = UserTypes.Individual,
                Status = UserStatuses.Active,
                PayoutStatus = PayoutStatuses.NotConnected,
                CreatedAt = DateTimeOffset.UtcNow
            },
            new User
            {
                Id = approvedCharityId,
                Email = "approved@charity.org",
                PasswordHash = "hash",
                FullName = "Approved Charity",
                Role = UserRoles.User,
                UserType = UserTypes.Charity,
                CharityStatus = CharityStatuses.Approved,
                Status = UserStatuses.Active,
                PayoutStatus = PayoutStatuses.NotConnected,
                CreatedAt = DateTimeOffset.UtcNow
            },
            new User
            {
                Id = pendingCharityId,
                Email = "pending@charity.org",
                PasswordHash = "hash",
                FullName = "Pending Charity",
                Role = UserRoles.User,
                UserType = UserTypes.Charity,
                CharityStatus = CharityStatuses.Pending,
                Status = UserStatuses.Active,
                PayoutStatus = PayoutStatuses.NotConnected,
                CreatedAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync();

        var service = CreateCharityService(db);

        // Charity cannot follow another charity
        var charityFollow = await service.FollowCharityAsync(pendingCharityId, approvedCharityId);
        Assert.False(charityFollow.Succeeded);
        Assert.Equal(CharityErrorKind.Forbidden, charityFollow.ErrorKind);

        // Individual cannot follow Pending charity
        var followPending = await service.FollowCharityAsync(indivId, pendingCharityId);
        Assert.False(followPending.Succeeded);
        Assert.Equal(CharityErrorKind.NotFound, followPending.ErrorKind);

        // Individual follows Approved charity (idempotent on repeat)
        Assert.True((await service.FollowCharityAsync(indivId, approvedCharityId)).Succeeded);
        Assert.True((await service.FollowCharityAsync(indivId, approvedCharityId)).Succeeded);

        var charity = await db.Users.SingleAsync(u => u.Id == approvedCharityId);
        Assert.Equal(1, charity.FollowerCount);

        var followed = await service.GetFollowedCharitiesAsync(indivId);
        Assert.Single(followed.Value!);

        // Unfollow decrements follower_count
        Assert.True((await service.UnfollowCharityAsync(indivId, approvedCharityId)).Succeeded);
        charity = await db.Users.SingleAsync(u => u.Id == approvedCharityId);
        Assert.Equal(0, charity.FollowerCount);
    }
}
