using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Hawli.ApiGateway.Ingestion;
using Hawli.BuildingBlocks;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Health;
using Hawli.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    // Allow proxied post video uploads up to 100 MB (plus small overhead).
    options.Limits.MaxRequestBodySize = 110_000_000;
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHawliHealthChecks();
builder.Services.AddHawliMessaging(builder.Configuration);
builder.Services.Configure<PaymentWebhookOptions>(builder.Configuration.GetSection(PaymentWebhookOptions.SectionName));
builder.Services.AddSingleton<IPaymentWebhookSignatureVerifier, PaymentWebhookSignatureVerifier>();
builder.Services.Configure<PayPalWebhookOptions>(builder.Configuration.GetSection(PayPalWebhookOptions.SectionName));
builder.Services.AddHttpClient<IPayPalWebhookVerifier, PayPalWebhookVerifier>();
builder.Services.Configure<PisWebhookOptions>(builder.Configuration.GetSection(PisWebhookOptions.SectionName));
builder.Services.AddSingleton<IPisWebhookVerifier, PisWebhookVerifier>();

var jwtSection = builder.Configuration.GetSection("Jwt");
var issuer = jwtSection["Issuer"] ?? "hawli-auth";
var audience = jwtSection["Audience"] ?? "hawli-api";
var signingKey = jwtSection["SigningKey"] ?? "hawli-dev-super-secret-signing-key-min-32-chars!";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("UserOrAdmin", policy =>
        policy.RequireAuthenticatedUser().RequireRole("User", "Admin"));
    options.AddPolicy("AdminOnly", policy =>
        policy.RequireAuthenticatedUser().RequireRole("Admin"));
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? ["http://localhost:4200"];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularSpa", policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()
            .WithExposedHeaders(HawliHeaders.CorrelationId));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("standard", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue("RateLimiting:DefaultPermitLimit", 100);
        var windowSeconds = config.GetValue("RateLimiting:DefaultWindowSeconds", 60);

        var key = httpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                  ?? httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? httpContext.Connection.RemoteIpAddress?.ToString()
                  ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueLimit = 0
        });
    });

    options.AddPolicy("guest-checkout", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue("RateLimiting:GuestCheckoutPermitLimit", 10);
        var windowSeconds = config.GetValue("RateLimiting:GuestCheckoutWindowSeconds", 60);

        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown-ip";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(windowSeconds),
            QueueLimit = 0
        });
    });
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHawliCorrelationId();
app.UseCors("AngularSpa");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHawliHealthChecks();
app.MapReverseProxy();

app.Run();

public partial class Program;
