using System.Text.Json;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Media;
using Hawli.PosterService.Messaging;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.PosterService.Tests;

public class CreatePostAndMediaTests
{
    private static PosterDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PosterDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PosterDbContext(options);
    }

    [Fact]
    public void MediaPresignService_ValidatesMimeTypesAndSizes()
    {
        var storage = new MinioMediaStorageClient(Options.Create(new MediaStorageOptions()));
        var service = new MediaPresignService(storage);
        var creatorId = Guid.NewGuid();

        var imgOk = service.CreateUploadUrl(creatorId, new MediaUploadUrlRequest("photo.jpg", "image/jpeg", 5 * 1024 * 1024));
        Assert.True(imgOk.Succeeded);
        Assert.Equal(MediaTypes.Image, imgOk.Response!.MediaType);
        Assert.Contains("hawli-media-public", imgOk.Response.UploadUrl);

        var imgTooBig = service.CreateUploadUrl(creatorId, new MediaUploadUrlRequest("huge.png", "image/png", 15 * 1024 * 1024));
        Assert.False(imgTooBig.Succeeded);

        var vidOk = service.CreateUploadUrl(creatorId, new MediaUploadUrlRequest("clip.mp4", "video/mp4", 50 * 1024 * 1024));
        Assert.True(vidOk.Succeeded);
        Assert.Equal(MediaTypes.Video, vidOk.Response!.MediaType);

        var badMime = service.CreateUploadUrl(creatorId, new MediaUploadUrlRequest("doc.pdf", "application/pdf", 1024));
        Assert.False(badMime.Succeeded);
    }

    [Fact]
    public async Task CreatePostHandler_EligibleCharity_CreatesActivePost_StagesOutbox_AndIsIdempotent()
    {
        await using var db = CreateDbContext();
        var charityId = Guid.NewGuid();
        db.CreatorUsers.Add(new CreatorUserReadModel
        {
            Id = charityId,
            UserType = "Charity",
            CharityStatus = "Approved",
            Status = "Active",
            PayoutStatus = "Verified"
        });
        await db.SaveChangesAsync();

        var storage = new MinioMediaStorageClient(Options.Create(new MediaStorageOptions()));
        var handler = new CreatePostHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor { CorrelationId = "corr-post-1" }),
            storage,
            NullLogger<CreatePostHandler>.Instance);

        var cmd = new CreatePostCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            charityId,
            "Winter Relief",
            "Providing blankets and food",
            10000m,
            "USD",
            DateTimeOffset.UtcNow.AddDays(20),
            [new PostMediaItem($"posts/{charityId:D}/img.jpg", "image/jpeg", 2048, 0)],
            DateTimeOffset.UtcNow);

        var created = await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None);
        Assert.True(created);

        // Duplicate delivery with same MessageId or SubmissionId
        var duplicate = await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None);
        Assert.False(duplicate);

        var post = await db.Posts.Include(p => p.Media).SingleAsync();
        Assert.Equal(PostStatuses.Active, post.Status);
        Assert.Null(post.Category);
        Assert.Equal("Winter Relief", post.Title);
        Assert.Single(post.Media);

        var outbox = await db.OutboxMessages.SingleAsync();
        Assert.Equal(HawliTopology.Exchanges.Events, outbox.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PostCreated, outbox.RoutingKey);
        var evt = JsonSerializer.Deserialize<PostCreatedEvent>(outbox.Payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(evt);
        Assert.Equal("Charity", evt!.CreatorType);
        Assert.Equal(post.Id, evt.PostId);
    }

    [Fact]
    public async Task CreatePostHandler_UnverifiedPayoutOrPendingCharity_DoesNotCreatePost()
    {
        await using var db = CreateDbContext();
        var unverifiedIndId = Guid.NewGuid();
        var pendingCharityId = Guid.NewGuid();
        db.CreatorUsers.AddRange(
            new CreatorUserReadModel
            {
                Id = unverifiedIndId,
                UserType = "Individual",
                Status = "Active",
                PayoutStatus = "Pending"
            },
            new CreatorUserReadModel
            {
                Id = pendingCharityId,
                UserType = "Charity",
                CharityStatus = "Pending",
                Status = "Active",
                PayoutStatus = "Verified"
            });
        await db.SaveChangesAsync();

        var storage = new MinioMediaStorageClient(Options.Create(new MediaStorageOptions()));
        var handler = new CreatePostHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            storage,
            NullLogger<CreatePostHandler>.Instance);

        var cmd1 = new CreatePostCommand(Guid.NewGuid(), Guid.NewGuid(), unverifiedIndId, null, "Story", 500m, "USD", null, [], DateTimeOffset.UtcNow);
        var cmd2 = new CreatePostCommand(Guid.NewGuid(), Guid.NewGuid(), pendingCharityId, null, "Story", 500m, "USD", null, [], DateTimeOffset.UtcNow);

        Assert.False(await handler.HandleAsync(cmd1, cmd1.MessageId, CancellationToken.None));
        Assert.False(await handler.HandleAsync(cmd2, cmd2.MessageId, CancellationToken.None));
        Assert.Empty(await db.Posts.ToListAsync());
    }

    [Fact]
    public async Task CreatePostHandler_UnverifiedProvider_WithPaypalOrIban_CreatesActivePost()
    {
        await using var db = CreateDbContext();
        var indivId = Guid.NewGuid();
        db.CreatorUsers.Add(new CreatorUserReadModel
        {
            Id = indivId,
            FullName = "Ali",
            UserType = "Individual",
            Status = "Active",
            PayoutStatus = "NotConnected"
        });
        await db.SaveChangesAsync();

        var storage = new MinioMediaStorageClient(Options.Create(new MediaStorageOptions()));
        var handler = new CreatePostHandler(
            db,
            new ProcessedMessageStore(),
            new OutboxWriter(new CorrelationIdAccessor()),
            storage,
            NullLogger<CreatePostHandler>.Instance);

        var cmd = new CreatePostCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            indivId,
            "Direct Aid",
            "Support via PayPal or IBAN",
            500m,
            "USD",
            null,
            [],
            DateTimeOffset.UtcNow,
            PaypalLink: "https://paypal.me/ali",
            BankIban: "DE89370400440532013000",
            BankDetails: "Commerzbank");

        Assert.True(await handler.HandleAsync(cmd, cmd.MessageId, CancellationToken.None));
        var post = await db.Posts.SingleAsync();
        Assert.Equal("https://paypal.me/ali", post.PaypalLink);
        Assert.Equal("DE89370400440532013000", post.BankIban);
        Assert.Equal("Commerzbank", post.BankDetails);
    }

    [Fact]
    public async Task LocalMediaStorageClient_SavesAndServesMedia_AndBlocksPathTraversal()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"hawli-media-test-{Guid.NewGuid():N}");
        try
        {
            var options = Options.Create(new MediaStorageOptions
            {
                Provider = "Local",
                LocalRootPath = tempRoot,
                PublicBaseUrl = "http://localhost:5000/api/posts/media"
            });

            var localStorage = new LocalMediaStorageClient(options);
            var presignService = new MediaPresignService(localStorage);
            var creatorId = Guid.NewGuid();

            var presign = presignService.CreateUploadUrl(creatorId, new MediaUploadUrlRequest("relief photo.jpg", "image/jpeg", 1024));
            Assert.True(presign.Succeeded);
            Assert.StartsWith("http://localhost:5000/api/posts/media/upload/posts/", presign.Response!.UploadUrl);
            Assert.StartsWith("http://localhost:5000/api/posts/media/files/posts/", presign.Response.PublicUrl);

            var payload = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4 };
            await using (var stream = new MemoryStream(payload))
            {
                var saveResult = await localStorage.SaveAsync(presign.Response.StorageKey, stream, MediaPresignService.MaxImageBytes);
                Assert.True(saveResult.Succeeded);
            }

            var found = localStorage.TryGetFile(presign.Response.StorageKey, out var fullPath, out var contentType);
            Assert.True(found);
            Assert.Equal("image/jpeg", contentType);
            Assert.Equal(payload, await File.ReadAllBytesAsync(fullPath));

            // Exceeding maxBytes is rejected and does not leave a file behind.
            await using (var oversized = new MemoryStream(new byte[32]))
            {
                var tooBig = await localStorage.SaveAsync($"posts/{creatorId:D}/big.mp4", oversized, maxBytes: 16);
                Assert.False(tooBig.Succeeded);
                Assert.False(localStorage.TryGetFile($"posts/{creatorId:D}/big.mp4", out _, out _));
            }

            // Path traversal is rejected.
            await using (var traversal = new MemoryStream(payload))
            {
                var badSave = await localStorage.SaveAsync("../../evil.jpg", traversal, MediaPresignService.MaxImageBytes);
                Assert.False(badSave.Succeeded);
            }
            Assert.False(localStorage.TryGetFile("../../evil.jpg", out _, out _));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task CampaignService_ResolvesMediaUrl_FromActiveStorageProvider()
    {
        await using var db = CreateDbContext();
        var creatorId = Guid.NewGuid();
        var postId = Guid.NewGuid();
        var storageKey = $"posts/{creatorId:D}/demo-video.mp4";

        db.CreatorUsers.Add(new CreatorUserReadModel
        {
            Id = creatorId,
            FullName = "Relief Org",
            UserType = "Charity",
            CharityStatus = "Approved",
            Status = "Active",
            PayoutStatus = "Verified"
        });
        db.Posts.Add(new Post
        {
            Id = postId,
            SubmissionId = Guid.NewGuid(),
            CreatorId = creatorId,
            Title = "Video Campaign",
            Description = "Stored locally first, migrated to cloud later",
            GoalAmount = 1000m,
            Status = PostStatuses.Active,
            CreatedAt = DateTimeOffset.UtcNow,
            Media =
            {
                new PostMedia
                {
                    Id = Guid.NewGuid(),
                    PostId = postId,
                    MediaType = MediaTypes.Video,
                    StorageKey = storageKey,
                    Url = $"http://localhost:5000/api/posts/media/files/{storageKey}",
                    SortOrder = 0
                }
            }
        });
        await db.SaveChangesAsync();

        // When switched to cloud (MinIO/S3), existing StorageKey resolves to the cloud URL automatically.
        var cloudStorage = new MinioMediaStorageClient(Options.Create(new MediaStorageOptions
        {
            Endpoint = "https://cdn.hawli.org",
            PublicBucket = "hawli-media-public"
        }));
        var campaignService = new Campaigns.CampaignService(db, cloudStorage);

        var postDto = await campaignService.GetPostByIdAsync(postId);
        Assert.True(postDto.Succeeded);
        Assert.Single(postDto.Value!.Media);
        Assert.Equal($"https://cdn.hawli.org/hawli-media-public/{storageKey}", postDto.Value.Media[0].Url);
    }
}
