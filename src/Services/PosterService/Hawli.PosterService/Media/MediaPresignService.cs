using System.ComponentModel.DataAnnotations;
using Hawli.PosterService.Domain;

namespace Hawli.PosterService.Media;

public sealed record MediaUploadUrlRequest(
    [Required, MaxLength(200)] string FileName,
    [Required, MaxLength(100)] string ContentType,
    [Range(1, long.MaxValue)] long SizeBytes);

public sealed record MediaUploadUrlResponse(
    string UploadUrl,
    string PublicUrl,
    string StorageKey,
    string MediaType,
    DateTimeOffset ExpiresAt);

public sealed class MediaPresignService
{
    public const long MaxImageBytes = 10L * 1024 * 1024;
    public const long MaxVideoBytes = 100L * 1024 * 1024;

    private static readonly HashSet<string> ImageMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    private static readonly HashSet<string> VideoMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "video/mp4"
    };

    private readonly IMediaStorageClient _storageClient;

    public MediaPresignService(IMediaStorageClient storageClient)
    {
        _storageClient = storageClient;
    }

    public static bool TryValidateMedia(
        string? rawContentType,
        long? sizeBytes,
        out string mediaType,
        out long maxBytes,
        out string? error)
    {
        mediaType = string.Empty;
        maxBytes = 0;
        error = null;

        var contentType = rawContentType?.Split(';')[0].Trim() ?? string.Empty;
        if (ImageMimeTypes.Contains(contentType))
        {
            maxBytes = MaxImageBytes;
            if (sizeBytes.HasValue && sizeBytes.Value > MaxImageBytes)
            {
                error = "Image size must not exceed 10 MB.";
                return false;
            }

            mediaType = MediaTypes.Image;
            return true;
        }

        if (VideoMimeTypes.Contains(contentType))
        {
            maxBytes = MaxVideoBytes;
            if (sizeBytes.HasValue && sizeBytes.Value > MaxVideoBytes)
            {
                error = "Video size must not exceed 100 MB.";
                return false;
            }

            mediaType = MediaTypes.Video;
            return true;
        }

        error = "Unsupported media MIME type. Allowed: image/jpeg, image/png, image/webp, video/mp4.";
        return false;
    }

    public (bool Succeeded, MediaUploadUrlResponse? Response, string? Error) CreateUploadUrl(
        Guid creatorId,
        MediaUploadUrlRequest request)
    {
        if (!TryValidateMedia(request.ContentType, request.SizeBytes, out var mediaType, out _, out var error))
        {
            return (false, null, error);
        }

        var contentType = request.ContentType.Split(';')[0].Trim();
        var (uploadUrl, publicUrl, storageKey, expiresAt) = _storageClient.CreatePresignedUploadUrl(
            creatorId,
            request.FileName,
            contentType);

        return (true, new MediaUploadUrlResponse(uploadUrl, publicUrl, storageKey, mediaType, expiresAt), null);
    }
}
