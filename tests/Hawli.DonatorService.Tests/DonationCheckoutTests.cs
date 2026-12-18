using System.Net;
using System.Text;
using Hawli.DonatorService.Checkout;
using Hawli.DonatorService.Domain;
using Hawli.DonatorService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hawli.DonatorService.Tests;

public class DonationCheckoutTests
{
    private static DonatorDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<DonatorDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new DonatorDbContext(options);
    }

    private static DonationService CreateService(DonatorDbContext db) =>
        new(db, new SimulatedPaymentCheckoutClient(Options.Create(new PaymentGatewayOptions())));

    private static async Task<(Guid PostId, Guid CreatorId)> SeedActivePostAsync(
        DonatorDbContext db,
        bool verifiedPayout = true,
        string? paypalLink = null,
        string? bankIban = null)
    {
        var creatorId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        db.Users.Add(new DonatorUserReadModel
        {
            Id = creatorId,
            FullName = "Creator Org",
            Status = "Active",
            PayoutAccountId = verifiedPayout ? "acct_verified_1" : null,
            PayoutStatus = verifiedPayout ? "Verified" : "Pending"
        });

        db.Posts.Add(new DonatorPostReadModel
        {
            Id = postId,
            CreatorId = creatorId,
            Title = "Medical Aid",
            Currency = "USD",
            Status = "Active",
            PaypalLink = paypalLink,
            BankIban = bankIban
        });

        await db.SaveChangesAsync();
        return (postId, creatorId);
    }

    [Fact]
    public async Task Checkout_Guest_SupportsSecret_NameOnly_And_NameAndComment()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db);
        var service = CreateService(db);

        // 1. Secret guest
        var secret = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 50m, DonationVisibilities.Secret, GuestEmail: "secret@guest.com"),
            authenticatedUserId: null);
        Assert.True(secret.Succeeded);
        Assert.Contains("acct_verified_1", secret.Value!.CheckoutUrl);

        // 2. Public guest without name -> validation error
        var missingName = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 25m, DonationVisibilities.NameOnly),
            authenticatedUserId: null);
        Assert.False(missingName.Succeeded);
        Assert.Equal(DonatorErrorKind.Validation, missingName.ErrorKind);

        // 3. NameAndComment guest
        var named = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 100m, DonationVisibilities.NameAndComment, GuestName: "Guest Layla", SupporterComment: "Stay strong!"),
            authenticatedUserId: null);
        Assert.True(named.Succeeded);

        // Mark both succeeded to test public donor wall masking
        foreach (var d in await db.Donations.ToListAsync())
        {
            d.Status = DonationStatuses.Succeeded;
        }
        await db.SaveChangesAsync();

        var publicDonations = await service.GetPublicPostDonationsAsync(postId);
        Assert.Equal(2, publicDonations.Count);
        Assert.Contains(publicDonations, d => d.DonorDisplayName == "Anonymous Supporter" && d.SupporterComment == null);
        Assert.Contains(publicDonations, d => d.DonorDisplayName == "Guest Layla" && d.SupporterComment == "Stay strong!");
    }

    [Fact]
    public async Task Checkout_UnverifiedCreatorPayout_ReturnsValidationError()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: false);
        var service = CreateService(db);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 50m, DonationVisibilities.Secret),
            authenticatedUserId: null);

        Assert.False(res.Succeeded);
        Assert.Equal(DonatorErrorKind.Validation, res.ErrorKind);
    }

    [Fact]
    public async Task Checkout_UnverifiedCreatorPayoutWithPaypalLink_SucceedsUsingPaypalUrl()
    {
        await using var db = CreateDbContext();
        const string paypalUrl = "https://paypal.me/hawlicharity";
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: false, paypalLink: paypalUrl);
        var service = CreateService(db);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 50m, DonationVisibilities.Secret),
            authenticatedUserId: null);

        Assert.True(res.Succeeded);
        Assert.Contains("paypal.com", res.Value!.CheckoutUrl);
        Assert.Contains("amount=50.00", res.Value.CheckoutUrl);
        Assert.StartsWith("pp_ord_", res.Value.GatewayPaymentId);
        Assert.Equal(PaymentMethods.PayPal, res.Value.PaymentMethod);
    }

    [Fact]
    public async Task Checkout_ExplicitPayPalOnVerifiedCreator_UsesPayPalOrdersClient()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: true, paypalLink: "https://paypal.me/hawlicharity");
        var service = CreateService(db);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 40m, DonationVisibilities.Secret, PaymentMethod: PaymentMethods.PayPal),
            authenticatedUserId: null);

        Assert.True(res.Succeeded);
        Assert.Equal(PaymentMethods.PayPal, res.Value!.PaymentMethod);
        Assert.StartsWith("pp_ord_", res.Value.GatewayPaymentId);
        Assert.Contains($"custom_id={res.Value.DonationId:D}", res.Value.CheckoutUrl);
    }

    [Fact]
    public async Task Checkout_BankTransferPis_UsesBankIbanAndLocksAmount()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: false, bankIban: "DE89 3704 0044 0532 0130 00");
        var service = CreateService(db);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 120m, DonationVisibilities.NameOnly, GuestName: "Tariq", PaymentMethod: PaymentMethods.BankTransferPis),
            authenticatedUserId: null);

        Assert.True(res.Succeeded);
        Assert.Equal(PaymentMethods.BankTransferPis, res.Value!.PaymentMethod);
        Assert.StartsWith("pis_pay_", res.Value.GatewayPaymentId);
        Assert.Contains("iban=DE89370400440532013000", res.Value.CheckoutUrl);
        Assert.Contains("amount=120.00", res.Value.CheckoutUrl);
    }

    [Fact]
    public async Task MyDonations_ReturnsFullHistoryForRegisteredUser()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db);
        var donorId = Guid.NewGuid();
        db.Users.Add(new DonatorUserReadModel
        {
            Id = donorId,
            FullName = "Registered Ali",
            Status = "Active",
            PayoutStatus = "NotConnected"
        });
        await db.SaveChangesAsync();

        var service = CreateService(db);
        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 75m, DonationVisibilities.Secret),
            authenticatedUserId: donorId);
        Assert.True(res.Succeeded);

        var mine = await service.GetMyDonationsAsync(donorId);
        var item = Assert.Single(mine);
        Assert.Equal(75m, item.Amount);
        Assert.True(item.IsAnonymous);
        Assert.Equal("Medical Aid", item.PostTitle);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handler;
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
            => _handler = handler;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return await _handler(request);
        }
    }

    [Fact]
    public async Task StripePaymentCheckoutClient_WhenLiveModeConfigured_CreatesStripeCheckoutSession()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"id\":\"cs_test_12345\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_12345\"}",
                Encoding.UTF8,
                "application/json")
        }));

        var client = new StripePaymentCheckoutClient(
            new HttpClient(handler),
            Options.Create(new PaymentGatewayOptions
            {
                BaseUrl = "https://api.stripe.com",
                SecretKey = "sk_test_dummy_key",
                UseSimulation = false,
                SuccessUrl = "http://localhost:4200/checkout/success",
                CancelUrl = "http://localhost:4200/checkout/cancel"
            }));

        var donationId = Guid.NewGuid();
        var postId = Guid.NewGuid();

        var result = await client.CreateDirectPayoutSessionAsync(donationId, postId, 25.50m, "USD", "acct_sim_1");

        Assert.Equal("cs_test_12345", result.GatewayPaymentId);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_12345", result.CheckoutUrl);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal("https://api.stripe.com/v1/checkout/sessions", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization?.Scheme);
        Assert.Equal("sk_test_dummy_key", handler.LastRequest.Headers.Authorization?.Parameter);
        Assert.Equal(donationId.ToString("D"), handler.LastRequest.Headers.GetValues("Idempotency-Key").Single());
        Assert.Contains("mode=payment", handler.LastBody);
        Assert.Contains("unit_amount%5D=2550", handler.LastBody);
        Assert.Contains("currency%5D=usd", handler.LastBody);
        Assert.Contains($"client_reference_id={donationId:D}", handler.LastBody);
        Assert.DoesNotContain("transfer_data", handler.LastBody);
    }

    [Fact]
    public async Task Checkout_UnverifiedCreatorPayout_WhenStripeDirectPaymentsEnabled_SucceedsWithCard()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: false);

        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"id\":\"cs_test_direct_1\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_direct_1\"}",
                Encoding.UTF8,
                "application/json")
        }));

        var stripeOptions = Options.Create(new PaymentGatewayOptions
        {
            BaseUrl = "https://api.stripe.com",
            SecretKey = "sk_test_dummy_key",
            UseSimulation = false,
            UseDirectPayoutDestination = false
        });

        var service = new DonationService(
            db,
            new StripePaymentCheckoutClient(new HttpClient(handler), stripeOptions),
            paymentGatewayOptions: stripeOptions);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 30m, DonationVisibilities.Secret, PaymentMethod: PaymentMethods.Card),
            authenticatedUserId: null);

        Assert.True(res.Succeeded);
        Assert.Equal(PaymentMethods.Card, res.Value!.PaymentMethod);
        Assert.Equal("cs_test_direct_1", res.Value.GatewayPaymentId);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_direct_1", res.Value.CheckoutUrl);
    }

    [Fact]
    public async Task Checkout_BankTransferPis_WhenUseStripeEnabled_CreatesStripeBankCheckoutSession()
    {
        await using var db = CreateDbContext();
        var (postId, _) = await SeedActivePostAsync(db, verifiedPayout: false, bankIban: "DE89 3704 0044 0532 0130 00");

        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"id\":\"cs_test_bank_1\",\"url\":\"https://checkout.stripe.com/c/pay/cs_test_bank_1\"}",
                Encoding.UTF8,
                "application/json")
        }));

        var stripeOptions = Options.Create(new PaymentGatewayOptions
        {
            BaseUrl = "https://api.stripe.com",
            SecretKey = "sk_test_dummy_key",
            UseSimulation = false
        });
        var pisOptions = Options.Create(new PisOptions { UseStripe = true });

        var service = new DonationService(
            db,
            new StripePaymentCheckoutClient(new HttpClient(handler), stripeOptions),
            pisInitiationClient: new PisInitiationClient(new HttpClient(handler), pisOptions, stripeOptions),
            paymentGatewayOptions: stripeOptions,
            pisOptions: pisOptions);

        var res = await service.CreateCheckoutAsync(
            new CreateCheckoutRequest(postId, 50m, DonationVisibilities.Secret, PaymentMethod: PaymentMethods.BankTransferPis),
            authenticatedUserId: null);

        Assert.True(res.Succeeded);
        Assert.Equal(PaymentMethods.BankTransferPis, res.Value!.PaymentMethod);
        Assert.Equal("cs_test_bank_1", res.Value.GatewayPaymentId);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_bank_1", res.Value.CheckoutUrl);
        Assert.Contains("payment_method_types%5B0%5D=us_bank_account", handler.LastBody);
        Assert.Contains("beneficiary_iban%5D=DE89370400440532013000", handler.LastBody);
    }
}
