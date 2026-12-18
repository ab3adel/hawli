using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.UserService.Payouts;

public sealed record PayoutOnboardingResponse(
    string PayoutAccountId,
    string PayoutStatus,
    string OnboardingUrl);

public sealed record PayoutOnboardingWebhookPayload(
    Guid EventId,
    string PayoutAccountId,
    bool ChargesEnabled,
    bool PayoutsEnabled);

public sealed class PayoutOnboardingService
{
    public const string WebhookConsumerName = "UserService.PayoutWebhook";

    private readonly UserDbContext _db;
    private readonly IPayoutGatewayClient _gatewayClient;
    private readonly IProcessedMessageStore _processedMessages;

    public PayoutOnboardingService(
        UserDbContext db,
        IPayoutGatewayClient gatewayClient,
        IProcessedMessageStore processedMessages)
    {
        _db = db;
        _gatewayClient = gatewayClient;
        _processedMessages = processedMessages;
    }

    public async Task<(bool Succeeded, PayoutOnboardingResponse? Response, string? Error)> InitiateOnboardingAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return (false, null, "User not found.");
        }

        if (user.Status == UserStatuses.Banned)
        {
            return (false, null, "Banned accounts cannot onboard payouts.");
        }

        var (accountId, onboardingUrl) = await _gatewayClient.CreateOnboardingLinkAsync(
            user.Id,
            user.Email,
            user.PayoutAccountId,
            cancellationToken);

        user.PayoutAccountId = accountId;
        if (user.PayoutStatus == PayoutStatuses.NotConnected)
        {
            user.PayoutStatus = PayoutStatuses.Pending;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return (true, new PayoutOnboardingResponse(accountId, user.PayoutStatus, onboardingUrl), null);
    }

    public async Task<bool> HandleWebhookAsync(
        PayoutOnboardingWebhookPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (await _processedMessages.HasBeenProcessedAsync(_db, payload.EventId, WebhookConsumerName, cancellationToken))
        {
            return true;
        }

        var user = await _db.Users.FirstOrDefaultAsync(
            u => u.PayoutAccountId == payload.PayoutAccountId,
            cancellationToken);

        if (user is null)
        {
            return false;
        }

        user.PayoutStatus = payload.ChargesEnabled && payload.PayoutsEnabled
            ? PayoutStatuses.Verified
            : PayoutStatuses.Pending;

        _processedMessages.MarkProcessed(_db, payload.EventId, WebhookConsumerName);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
