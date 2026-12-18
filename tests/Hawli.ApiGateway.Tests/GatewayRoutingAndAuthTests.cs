using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Hawli.BuildingBlocks.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Hawli.ApiGateway.Tests;

public class GatewayRoutingAndAuthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string SigningKey = "hawli-dev-super-secret-signing-key-min-32-chars!";
    private readonly WebApplicationFactory<Program> _factory;

    public GatewayRoutingAndAuthTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:GuestCheckoutPermitLimit"] = "3",
                    ["RateLimiting:GuestCheckoutWindowSeconds"] = "60"
                });
            });
        });
    }

    private static string CreateJwt(string role, string userType = "Individual")
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString("D")),
            new Claim(ClaimTypes.Role, role),
            new Claim("role", role),
            new Claim("user_type", userType)
        };
        var token = new JwtSecurityToken(
            issuer: "hawli-auth",
            audience: "hawli-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsOk_AndEchoesCorrelationId()
    {
        var client = _factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add(HawliHeaders.CorrelationId, "gw-corr-123");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues(HawliHeaders.CorrelationId, out var values));
        Assert.Contains("gw-corr-123", values);
    }

    [Theory]
    [InlineData("GET", "/api/users/me")]
    [InlineData("GET", "/api/posts/following")]
    [InlineData("PUT", "/api/posts/media/upload/posts/11111111-1111-1111-1111-111111111111/photo.jpg")]
    [InlineData("POST", "/api/reports")]
    [InlineData("POST", "/api/issues")]
    [InlineData("GET", "/api/notifications")]
    [InlineData("GET", "/api/admin/dashboard")]
    public async Task ProtectedRoutes_WithoutToken_ReturnUnauthorized(string method, string path)
    {
        var client = _factory.CreateClient();
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AdminRoute_WithUserRole_ReturnsForbidden()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateJwt("User"));

        var response = await client.GetAsync("/api/admin/dashboard");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminRoute_WithAdminRole_PassesGatewayAuth()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateJwt("Admin"));

        var response = await client.GetAsync("/api/admin/dashboard");

        // Downstream AdminService is not running in unit test host, so YARP returns 502 BadGateway after passing AuthZ.
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GuestCheckout_EnforcesRateLimit()
    {
        var client = _factory.CreateClient();
        HttpResponseMessage? last = null;

        for (var i = 0; i < 4; i++)
        {
            last = await client.PostAsync("/api/donations/checkout", new StringContent("{}", Encoding.UTF8, "application/json"));
        }

        Assert.NotNull(last);
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
    }
}
