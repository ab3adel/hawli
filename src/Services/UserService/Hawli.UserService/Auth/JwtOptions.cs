namespace Hawli.UserService.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "hawli-auth";
    public string Audience { get; set; } = "hawli-api";
    public string SigningKey { get; set; } = "hawli-dev-super-secret-signing-key-min-32-chars!";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}
