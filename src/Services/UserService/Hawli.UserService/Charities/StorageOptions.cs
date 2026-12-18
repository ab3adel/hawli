namespace Hawli.UserService.Charities;

public sealed class StorageOptions
{
    public const string SectionName = "ObjectStorage";

    public string Endpoint { get; set; } = "http://localhost:9000";
    public string PrivateBucket { get; set; } = "hawli-charity-docs";
    public int PresignedUrlExpiryMinutes { get; set; } = 15;
}
