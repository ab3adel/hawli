using System.Text;
using Hawli.BuildingBlocks;
using Hawli.BuildingBlocks.Health;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Campaigns;
using Hawli.PosterService.Engagement;
using Hawli.PosterService.Media;
using Hawli.PosterService.Messaging;
using Hawli.PosterService.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    // Allow video uploads up to 100 MB (plus small overhead).
    options.Limits.MaxRequestBodySize = 110_000_000;
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHawliHealthChecks();
builder.Services.AddHawliMessaging(builder.Configuration);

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

builder.Services.AddAuthorization();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? "Host=localhost;Port=5432;Database=hawli_db;Username=hawli;Password=hawli_dev_password";
builder.Services.AddDbContext<PosterDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.Configure<MediaStorageOptions>(builder.Configuration.GetSection(MediaStorageOptions.SectionName));
var mediaStorageProvider = builder.Configuration[$"{MediaStorageOptions.SectionName}:Provider"]
                           ?? (builder.Environment.IsDevelopment() ? "Local" : "Minio");
if (string.Equals(mediaStorageProvider, "Local", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<LocalMediaStorageClient>();
    builder.Services.AddSingleton<IMediaStorageClient>(sp => sp.GetRequiredService<LocalMediaStorageClient>());
    builder.Services.AddSingleton<ILocalMediaStore>(sp => sp.GetRequiredService<LocalMediaStorageClient>());
}
else
{
    builder.Services.AddSingleton<IMediaStorageClient, MinioMediaStorageClient>();
}
builder.Services.AddSingleton<MediaPresignService>();
builder.Services.AddScoped<CampaignService>();
builder.Services.AddScoped<EngagementService>();
builder.Services.AddScoped<CreatePostHandler>();
builder.Services.AddScoped<PosterDonationsHandler>();
builder.Services.AddScoped<PosterModerationHandler>();
builder.Services.AddHostedService<CreatePostConsumer>();
builder.Services.AddHostedService<PosterDonationsConsumer>();
builder.Services.AddHostedService<PosterModerationConsumer>();
builder.Services.AddHostedService<PostExpirationWorker>();
builder.Services.AddHawliOutboxPublisher<PosterDbContext>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHawliCorrelationId();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHawliHealthChecks();

await app.InitializeHawliSchemaAsync<PosterDbContext>(async (db, _) =>
{
    await db.Database.ExecuteSqlRawAsync("""
        ALTER TABLE posts ADD COLUMN IF NOT EXISTS paypal_link varchar(500);
        ALTER TABLE posts ADD COLUMN IF NOT EXISTS bank_iban varchar(64);
        ALTER TABLE posts ADD COLUMN IF NOT EXISTS bank_details varchar(500);
        """);
});

app.Run();
