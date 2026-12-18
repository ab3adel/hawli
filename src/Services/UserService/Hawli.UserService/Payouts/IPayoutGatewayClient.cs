using Microsoft.Extensions.Options;

namespace Hawli.UserService.Payouts;

public interface IPayoutGatewayClient
{
    Task<(string AccountId, string OnboardingUrl)> CreateOnboardingLinkAsync(
        Guid userId,
        string email,
        string? existingAccountId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Local/dev connected-account onboarding link generator compatible with Stripe Connect Express flows.
/// </summary>
public sealed class SimulatedPayoutGatewayClient : IPayoutGatewayClient
{
    private readonly PayoutOptions _options;

    public SimulatedPayoutGatewayClient(IOptions<PayoutOptions> options)
    {
        _options = options.Value;
    }

    public Task<(string AccountId, string OnboardingUrl)> CreateOnboardingLinkAsync(
        Guid userId,
        string email,
        string? existingAccountId,
        CancellationToken cancellationToken = default)
    {
        var accountId = string.IsNullOrWhiteSpace(existingAccountId)
            ? $"acct_{userId:N}"[..21]
            : existingAccountId;

        var url = $"{_options.OnboardingBaseUrl}?account={Uri.EscapeDataString(accountId)}&return_url={Uri.EscapeDataString(_options.ReturnUrl)}";
        return Task.FromResult((accountId, url));
    }
}
