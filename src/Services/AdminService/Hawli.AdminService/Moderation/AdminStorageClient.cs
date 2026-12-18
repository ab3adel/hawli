using Microsoft.Extensions.Options;

namespace Hawli.AdminService.Moderation;

public sealed class AdminStorageOptions
{
    public const string SectionName = "ObjectStorage";

    public string Endpoint { get; set; } = "http://localhost:9000";
    public string PrivateBucket { get; set; } = "hawli-charity-docs";
    public int PresignedGetExpiryMinutes { get; set; } = 10;
}

public interface IAdminDocumentStorageClient
{
    string CreatePresignedGetUrl(string storageKey);
}

public sealed class MinioAdminDocumentStorageClient : IAdminDocumentStorageClient
{
    private readonly AdminStorageOptions _options;

    public MinioAdminDocumentStorageClient(IOptions<AdminStorageOptions> options)
    {
        _options = options.Value;
    }

    public string CreatePresignedGetUrl(string storageKey) =>
        $"{_options.Endpoint.TrimEnd('/')}/{_options.PrivateBucket}/{storageKey.TrimStart('/')}?X-Amz-Expires={_options.PresignedGetExpiryMinutes * 60}&response-content-disposition=inline";
}
