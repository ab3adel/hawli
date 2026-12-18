using System.Text;
using Hawli.AdminService.Dashboard;
using Hawli.AdminService.Moderation;
using Hawli.AdminService.Persistence;
using Hawli.AdminService.ReportsAndIssues;
using Hawli.BuildingBlocks;
using Hawli.BuildingBlocks.Health;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddDbContext<AdminDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.Configure<AdminStorageOptions>(builder.Configuration.GetSection(AdminStorageOptions.SectionName));
builder.Services.AddSingleton<IAdminDocumentStorageClient, MinioAdminDocumentStorageClient>();
builder.Services.AddScoped<ReportIssueService>();
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddHawliOutboxPublisher<AdminDbContext>();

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

await app.InitializeHawliSchemaAsync<AdminDbContext>();

app.Run();
