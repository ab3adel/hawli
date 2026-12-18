namespace Hawli.UserService.Payouts;

public sealed class PayoutOptions
{
    public const string SectionName = "PayoutGateway";

    public string WebhookSecret { get; set; } = "hawli-dev-payout-webhook-secret";
    public string OnboardingBaseUrl { get; set; } = "https://connect.stripe.com/express/oauth/authorize";
    public string ReturnUrl { get; set; } = "http://localhost:4200/profile?payout=return";
    public string RefreshUrl { get; set; } = "http://localhost:4200/profile?payout=refresh";
}
