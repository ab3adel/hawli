using System.Text;
using Hawli.BuildingBlocks;
using Hawli.BuildingBlocks.Health;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Auth;
using Hawli.UserService.Charities;
using Hawli.UserService.Domain;
using Hawli.UserService.Messaging;
using Hawli.UserService.Payouts;
using Hawli.UserService.Persistence;
using Hawli.UserService.Profiles;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHawliHealthChecks();
builder.Services.AddHawliMessaging(builder.Configuration);

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                       ?? "Host=localhost;Port=5432;Database=hawli_db;Username=hawli;Password=hawli_dev_password";
builder.Services.AddDbContext<UserDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
builder.Services.Configure<PayoutOptions>(builder.Configuration.GetSection(PayoutOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.AddSingleton<IPayoutGatewayClient, SimulatedPayoutGatewayClient>();
builder.Services.AddSingleton<IPrivateStorageClient, MinioPrivateStorageClient>();
builder.Services.AddSingleton<IHmacSignatureVerifier, HmacSignatureVerifier>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfileService>();
builder.Services.AddScoped<PayoutOnboardingService>();
builder.Services.AddScoped<CharityService>();
builder.Services.AddScoped<UserModerationHandler>();
builder.Services.AddHostedService<UserModerationConsumer>();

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

await app.InitializeHawliSchemaAsync<UserDbContext>(async (db, _) =>
{
    await db.Database.ExecuteSqlRawAsync("""
        ALTER TABLE users ADD COLUMN IF NOT EXISTS paypal_link varchar(500);
        ALTER TABLE users ADD COLUMN IF NOT EXISTS bank_iban varchar(64);
        ALTER TABLE users ADD COLUMN IF NOT EXISTS bank_details varchar(500);
        """);

    if (!await db.Users.AnyAsync(u => u.Role == UserRoles.Admin))
    {
        db.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Email = "admin@hawli.org",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
            FullName = "Hawli Platform Admin",
            Role = UserRoles.Admin,
            UserType = UserTypes.Individual,
            Status = UserStatuses.Active,
            PayoutStatus = PayoutStatuses.NotConnected,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
    }
});

app.Run();
