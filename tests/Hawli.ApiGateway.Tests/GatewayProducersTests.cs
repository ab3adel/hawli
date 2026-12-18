using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Hawli.ApiGateway.Ingestion;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Hawli.ApiGateway.Tests;

public class GatewayProducersTests
{
    private const string SigningKey = "hawli-dev-super-secret-signing-key-min-32-chars!";

    private sealed class FakePublisher : IMessagePublisher
    {
        public List<(string Exchange, string RoutingKey, object Message, Guid? MessageId)> Published { get; } = [];

        public void Publish<T>(string exchange, string routingKey, T message, Guid? messageId = null, string? correlationId = null)
        {
            Published.Add((exchange, routingKey, message!, messageId));
        }

        public void PublishRaw(string exchange, string routingKey, string jsonPayload, Guid messageId, string? correlationId = null)
            => throw new NotImplementedException();
    }

    private static (WebApplicationFactory<Program> Factory, FakePublisher Publisher) CreateFactory()
    {
        var fakePublisher = new FakePublisher();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IMessagePublisher>();
                services.AddSingleton<IMessagePublisher>(fakePublisher);
            });
        });
        return (factory, fakePublisher);
    }

    private static string CreateJwt(string role, string userType, string? charityStatus = null)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, role),
            new("role", role),
            new("user_type", userType)
        };
        if (charityStatus is not null)
        {
            claims.Add(new Claim("charity_status", charityStatus));
        }

        var token = new JwtSecurityToken(
            issuer: "hawli-auth",
            audience: "hawli-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    [Fact]
    public async Task PostCreate_ValidIndividual_PublishesCreatePostCommand_AndReturns202()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateJwt("User", "Individual"));

        var response = await client.PostAsJsonAsync("/api/posts", new SubmitPostRequest(
            Story: "Help rebuild local clinic",
            GoalAmount: 2500m,
            Currency: "USD",
            Title: "Clinic Relief",
            Deadline: DateTimeOffset.UtcNow.AddDays(15),
            MediaItems: [new PostMediaItem("posts/img.jpg", "image/jpeg", 2048, 0)]));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SubmitPostResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body!.SubmissionId);
        Assert.Equal("Queued", body.Status);

        var published = Assert.Single(publisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Commands, published.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PostCreate, published.RoutingKey);
        var cmd = Assert.IsType<CreatePostCommand>(published.Message);
        Assert.Equal(body.SubmissionId, cmd.SubmissionId);
        Assert.Equal(2500m, cmd.GoalAmount);
    }

    [Fact]
    public async Task PostCreate_PendingCharity_ReturnsForbidden()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateJwt("User", "Charity", "Pending"));

        var response = await client.PostAsJsonAsync("/api/posts", new SubmitPostRequest(
            Story: "Pending charity attempt",
            GoalAmount: 1000m));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task PaymentWebhook_InvalidSignature_ReturnsUnauthorized()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments")
        {
            Content = new StringContent("{\"eventId\":\"evt_1\",\"eventType\":\"payment.succeeded\"}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Webhook-Signature", "bad-sig");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task PaymentWebhook_ValidSignature_PublishesCommand_AndReturns200()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        const string payload = "{\"eventId\":\"evt_123\",\"eventType\":\"payment.succeeded\",\"amount\":5000}";
        var verifier = new PaymentWebhookSignatureVerifier(Options.Create(new PaymentWebhookOptions()));
        var sig = verifier.ComputeSignature(payload);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Webhook-Signature", sig);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var published = Assert.Single(publisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Commands, published.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PaymentWebhook, published.RoutingKey);
        var cmd = Assert.IsType<ProcessPaymentWebhookCommand>(published.Message);
        Assert.Equal("evt_123", cmd.GatewayEventId);
        Assert.Equal("payment.succeeded", cmd.EventType);
    }

    [Fact]
    public async Task PayPalWebhook_InvalidSignature_ReturnsUnauthorized()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments/paypal")
        {
            Content = new StringContent("{\"id\":\"WH-1\",\"event_type\":\"PAYMENT.CAPTURE.COMPLETED\"}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("PAYPAL-TRANSMISSION-SIG", "bad-sig");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task PayPalWebhook_ValidSignature_PublishesCommand_AndReturns200()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        const string payload = "{\"id\":\"WH-PP-99\",\"event_type\":\"PAYMENT.CAPTURE.COMPLETED\",\"resource\":{\"supplementary_data\":{\"related_ids\":{\"order_id\":\"pp_ord_1\"}}}}";
        var verifier = new PayPalWebhookVerifier(new HttpClient(), Options.Create(new PayPalWebhookOptions()));
        var sig = verifier.ComputeSignature(payload);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments/paypal")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("PAYPAL-TRANSMISSION-SIG", sig);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var published = Assert.Single(publisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Commands, published.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PaymentWebhook, published.RoutingKey);
        var cmd = Assert.IsType<ProcessPaymentWebhookCommand>(published.Message);
        Assert.Equal("WH-PP-99", cmd.GatewayEventId);
        Assert.Equal("PAYMENT.CAPTURE.COMPLETED", cmd.EventType);
    }

    [Fact]
    public async Task PisWebhook_InvalidSignature_ReturnsUnauthorized()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments/pis")
        {
            Content = new StringContent("{\"event_id\":\"pis_evt_1\",\"type\":\"payment_settled\"}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Pis-Signature", "bad-sig");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(publisher.Published);
    }

    [Fact]
    public async Task PisWebhook_ValidSignature_PublishesCommand_AndReturns200()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        const string payload = "{\"event_id\":\"pis_evt_2\",\"type\":\"payment_settled\",\"payment_id\":\"pis_pay_1\"}";
        var verifier = new PisWebhookVerifier(Options.Create(new PisWebhookOptions()));
        var sig = verifier.ComputeSignature(payload);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments/pis")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Pis-Signature", sig);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var published = Assert.Single(publisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Commands, published.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PaymentWebhook, published.RoutingKey);
        var cmd = Assert.IsType<ProcessPaymentWebhookCommand>(published.Message);
        Assert.Equal("pis_evt_2", cmd.GatewayEventId);
        Assert.Equal("payment_settled", cmd.EventType);
    }

    [Fact]
    public async Task PaymentWebhook_ValidStripeSignatureHeader_PublishesCommand_AndReturns200()
    {
        var (factory, publisher) = CreateFactory();
        using var _ = factory;
        var client = factory.CreateClient();

        const string payload = "{\"id\":\"evt_stripe_1\",\"type\":\"checkout.session.completed\",\"data\":{\"object\":{\"id\":\"cs_test_1\",\"payment_status\":\"paid\"}}}";
        var verifier = factory.Services.GetRequiredService<IPaymentWebhookSignatureVerifier>();
        var sig = verifier.ComputeStripeSignature(payload, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/payments")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Stripe-Signature", sig);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var published = Assert.Single(publisher.Published);
        Assert.Equal(HawliTopology.Exchanges.Commands, published.Exchange);
        Assert.Equal(HawliTopology.RoutingKeys.PaymentWebhook, published.RoutingKey);
        var cmd = Assert.IsType<ProcessPaymentWebhookCommand>(published.Message);
        Assert.Equal("evt_stripe_1", cmd.GatewayEventId);
        Assert.Equal("checkout.session.completed", cmd.EventType);
    }
}
