using System.Text;
using Hawli.BuildingBlocks;
using Hawli.BuildingBlocks.Health;
using Hawli.BuildingBlocks.Observability;
using Hawli.BuildingBlocks.Persistence;
using Hawli.DonatorService.Checkout;
using Hawli.DonatorService.Messaging;
using Hawli.DonatorService.Persistence;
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
builder.Services.AddDbContext<DonatorDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.Configure<PaymentGatewayOptions>(builder.Configuration.GetSection(PaymentGatewayOptions.SectionName));
builder.Services.Configure<PayPalOptions>(builder.Configuration.GetSection(PayPalOptions.SectionName));
builder.Services.Configure<PisOptions>(builder.Configuration.GetSection(PisOptions.SectionName));
builder.Services.AddHttpClient<IPaymentCheckoutClient, StripePaymentCheckoutClient>();
builder.Services.AddHttpClient<IPayPalOrdersClient, PayPalOrdersClient>();
builder.Services.AddHttpClient<IPisInitiationClient, PisInitiationClient>();
builder.Services.AddScoped<DonationService>();
builder.Services.AddScoped<PaymentWebhookHandler>();
builder.Services.AddHostedService<PaymentWebhookConsumer>();
builder.Services.AddHawliOutboxPublisher<DonatorDbContext>();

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

await app.InitializeHawliSchemaAsync<DonatorDbContext>();

app.Run();
