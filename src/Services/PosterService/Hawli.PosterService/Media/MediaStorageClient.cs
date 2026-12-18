using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Hawli.PosterService.Media;

public sealed class MediaStorageOptions
{
    public const string SectionName = "ObjectStorage";

    /// <summary>
    /// "Local" stores post media on the local filesystem (for development).
    /// "Minio" / "S3" / "Cloud" uses the object-storage bucket endpoint.
    /// </summary>
    public string Provider { get; set; } = "Minio";

    /// <summary>
    /// Root folder on disk when Provider is "Local" (relative to ContentRootPath or absolute).
    /// </summary>
    public string LocalRootPath { get; set; } = "uploads";

    /// <summary>
    /// Public base URL (typically through API Gateway) used to build local upload and file URLs.
    /// </summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5000/api/posts/media";

    public string Endpoint { get; set; } = "http://localhost:9000";
    public string PublicBucket { get; set; } = "hawli-media-public";
    public int PresignedUrlExpiryMinutes { get; set; } = 15;
}

public interface IMediaStorageClient
{
    (string UploadUrl, string PublicUrl, string StorageKey, DateTimeOffset ExpiresAt) CreatePresignedUploadUrl(
        Guid creatorId,
        string fileName,
        string contentType);

    string BuildPublicUrl(string storageKey);
}

public interface ILocalMediaStore
{
    Task<(bool Succeeded, string? Error)> SaveAsync(
        string storageKey,
        Stream content,
        long maxBytes,
        CancellationToken cancellationToken = default);

    bool TryGetFile(string storageKey, out string fullPath, out string contentType);
}

public sealed class LocalMediaStorageClient : IMediaStorageClient, ILocalMediaStore
{
    private static readonly Dictionary<string, string> ExtensionToMimeType = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".mp4"] = "video/mp4"
    };

    private readonly MediaStorageOptions _options;
    private readonly string _rootDirectory;

    public LocalMediaStorageClient(IOptions<MediaStorageOptions> options, IHostEnvironment? environment = null)
    {
        _options = options.Value;
        var configuredRoot = string.IsNullOrWhiteSpace(_options.LocalRootPath) ? "uploads" : _options.LocalRootPath;
        _rootDirectory = Path.IsPathRooted(configuredRoot)
            ? Path.GetFullPath(configuredRoot)
            : Path.GetFullPath(Path.Combine(environment?.ContentRootPath ?? Directory.GetCurrentDirectory(), configuredRoot));
    }

    public (string UploadUrl, string PublicUrl, string StorageKey, DateTimeOffset ExpiresAt) CreatePresignedUploadUrl(
        Guid creatorId,
        string fileName,
        string contentType)
    {
        var safeName = SanitizeFileName(fileName);
        var storageKey = $"posts/{creatorId:D}/{Guid.NewGuid():N}-{safeName}";
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.PresignedUrlExpiryMinutes);
        var baseUrl = _options.PublicBaseUrl.TrimEnd('/');
        var uploadUrl = $"{baseUrl}/upload/{EncodeStorageKey(storageKey)}";
        var publicUrl = BuildPublicUrl(storageKey);

        return (uploadUrl, publicUrl, storageKey, expiresAt);
    }

    public string BuildPublicUrl(string storageKey) =>
        $"{_options.PublicBaseUrl.TrimEnd('/')}/files/{EncodeStorageKey(storageKey)}";

    public async Task<(bool Succeeded, string? Error)> SaveAsync(
        string storageKey,
        Stream content,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveSafePath(storageKey, out var fullPath))
        {
            return (false, "Invalid media storage key.");
        }

        var parentDir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        var tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;
                while ((bytesRead = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    totalRead += bytesRead;
                    if (totalRead > maxBytes)
                    {
                        return (false, $"File size exceeds the maximum allowed limit of {maxBytes / (1024 * 1024)} MB.");
                    }

                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                }

                if (totalRead == 0)
                {
                    return (false, "Uploaded media file is empty.");
                }
            }

            File.Move(tempPath, fullPath, overwrite: true);
            return (true, null);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Best-effort cleanup of temp file.
                }
            }
        }
    }

    public bool TryGetFile(string storageKey, out string fullPath, out string contentType)
    {
        contentType = "application/octet-stream";
        if (!TryResolveSafePath(storageKey, out fullPath) || !File.Exists(fullPath))
        {
            fullPath = string.Empty;
            return false;
        }

        var ext = Path.GetExtension(fullPath);
        if (ExtensionToMimeType.TryGetValue(ext, out var mapped))
        {
            contentType = mapped;
        }

        return true;
    }

    private bool TryResolveSafePath(string storageKey, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(storageKey))
        {
            return false;
        }

        var normalizedKey = storageKey.Replace('\\', '/').TrimStart('/');
        if (normalizedKey.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var candidate = Path.GetFullPath(Path.Combine(_rootDirectory, normalizedKey));
        var rootWithSep = _rootDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? _rootDirectory
            : _rootDirectory + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        fullPath = candidate;
        return true;
    }

    private static string SanitizeFileName(string fileName)
    {
        var baseName = Path.GetFileName(fileName).Trim();
        if (string.IsNullOrWhiteSpace(baseName))
        {
            return "media.bin";
        }

        var chars = baseName.Select(ch =>
            char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' ? ch : '_').ToArray();
        return new string(chars);
    }

    private static string EncodeStorageKey(string storageKey) =>
        string.Join('/', storageKey.TrimStart('/').Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
}

public sealed class MinioMediaStorageClient : IMediaStorageClient
{
    private readonly MediaStorageOptions _options;

    public MinioMediaStorageClient(IOptions<MediaStorageOptions> options)
    {
        _options = options.Value;
    }

    public (string UploadUrl, string PublicUrl, string StorageKey, DateTimeOffset ExpiresAt) CreatePresignedUploadUrl(
        Guid creatorId,
        string fileName,
        string contentType)
    {
        var safeName = Path.GetFileName(fileName).Replace(' ', '_');
        var storageKey = $"posts/{creatorId:D}/{Guid.NewGuid():N}-{safeName}";
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(_options.PresignedUrlExpiryMinutes);
        var publicUrl = BuildPublicUrl(storageKey);
        var uploadUrl = $"{publicUrl}?X-Amz-Expires={_options.PresignedUrlExpiryMinutes * 60}&contentType={Uri.EscapeDataString(contentType)}";

        return (uploadUrl, publicUrl, storageKey, expiresAt);
    }

    public string BuildPublicUrl(string storageKey) =>
        $"{_options.Endpoint.TrimEnd('/')}/{_options.PublicBucket}/{storageKey.TrimStart('/')}";
}
