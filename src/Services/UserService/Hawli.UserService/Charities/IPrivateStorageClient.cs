using Microsoft.Extensions.Options;

namespace Hawli.UserService.Charities;

public interface IPrivateStorageClient
{
    (string UploadUrl, string StorageKey, DateTimeOffset ExpiresAt) CreatePresignedPutUrl(
        Guid charityUserId,
        string fileName,
        string contentType);
}

/// <summary>
/// Generates private S3/MinIO pre-signed PUT URLs scoped to the owning charity's prefix.
/// </summary>
public sealed class MinioPrivateStorageClient : IPrivateStorageClient
{
    private readonly StorageOptions _options;

    public MinioPrivateStorageClient(IOptions<StorageOptions> options)
    {
        _options = options.Value;
    }

    public (string UploadUrl, string StorageKey, DateTimeOffset ExpiresAt) CreatePresignedPutUrl(
        Guid charityUserId,
        string fileName,
        string contentType)
    {
        var safeName = Path.GetFileName(fileName).Replace(' ', '_');
        var storageKey = $"charities/{charityUserId:D}/{Guid.NewGuid():N}-{safeName}";
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.PresignedUrlExpiryMinutes);

        var uploadUrl =
            $"{_options.Endpoint.TrimEnd('/')}/{_options.PrivateBucket}/{storageKey}?X-Amz-Expires={_options.PresignedUrlExpiryMinutes * 60}&contentType={Uri.EscapeDataString(contentType)}";

        return (uploadUrl, storageKey, expiresAt);
    }
}
