using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Hawli.DonatorService.Domain;
using Hawli.DonatorService.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Hawli.DonatorService.Checkout;

public enum DonatorErrorKind
{
    NotFound,
    Validation,
    Forbidden
}

public sealed record DonatorResult<T>(bool Succeeded, T? Value, DonatorErrorKind? ErrorKind, string? ErrorMessage)
{
    public static DonatorResult<T> Ok(T value) => new(true, value, null, null);
    public static DonatorResult<T> Fail(DonatorErrorKind kind, string message) => new(false, default, kind, message);
}

public sealed class DonationService
{
    private readonly DonatorDbContext _db;
    private readonly IPaymentCheckoutClient _checkoutClient;
    private readonly IPayPalOrdersClient _payPalOrdersClient;
    private readonly IPisInitiationClient _pisInitiationClient;
    private readonly PaymentGatewayOptions _paymentGatewayOptions;
    private readonly PayPalOptions _payPalOptions;
    private readonly PisOptions _pisOptions;
    private readonly IOutboxWriter? _outboxWriter;

    public DonationService(
        DonatorDbContext db,
        IPaymentCheckoutClient checkoutClient,
        IPayPalOrdersClient? payPalOrdersClient = null,
        IPisInitiationClient? pisInitiationClient = null,
        IOptions<PaymentGatewayOptions>? paymentGatewayOptions = null,
        IOptions<PayPalOptions>? payPalOptions = null,
        IOptions<PisOptions>? pisOptions = null,
        IOutboxWriter? outboxWriter = null)
    {
        _db = db;
        _checkoutClient = checkoutClient;
        _payPalOrdersClient = payPalOrdersClient
                              ?? new PayPalOrdersClient(new HttpClient(), Options.Create(new PayPalOptions()));
        _pisInitiationClient = pisInitiationClient
                               ?? new PisInitiationClient(new HttpClient(), Options.Create(new PisOptions()));
        _paymentGatewayOptions = paymentGatewayOptions?.Value ?? new PaymentGatewayOptions();
        _payPalOptions = payPalOptions?.Value ?? new PayPalOptions();
        _pisOptions = pisOptions?.Value ?? new PisOptions();
        _outboxWriter = outboxWriter;
    }

    public async Task<DonatorResult<CheckoutSessionResponse>> CreateCheckoutAsync(
        CreateCheckoutRequest request,
        Guid? authenticatedUserId,
        CancellationToken cancellationToken = default)
    {
        if (!DonationVisibilities.Allowed.Contains(request.Visibility.Trim()))
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                "Visibility must be 'Secret', 'NameOnly', or 'NameAndComment'.");
        }

        var normalizedVisibility = DonationVisibilities.Allowed.First(
            v => v.Equals(request.Visibility.Trim(), StringComparison.OrdinalIgnoreCase));

        var isAnonymous = normalizedVisibility == DonationVisibilities.Secret;
        string? resolvedGuestName = null;
        string? resolvedGuestEmail = request.GuestEmail?.Trim();

        if (authenticatedUserId.HasValue)
        {
            var donor = await _db.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == authenticatedUserId.Value, cancellationToken);

            if (donor is not null && string.Equals(donor.Status, "Banned", StringComparison.OrdinalIgnoreCase))
            {
                return DonatorResult<CheckoutSessionResponse>.Fail(
                    DonatorErrorKind.Forbidden,
                    "Banned accounts cannot initiate donations.");
            }
        }
        else
        {
            if (!isAnonymous && string.IsNullOrWhiteSpace(request.GuestName))
            {
                return DonatorResult<CheckoutSessionResponse>.Fail(
                    DonatorErrorKind.Validation,
                    "GuestName is required when donating publicly as a guest.");
            }
            resolvedGuestName = isAnonymous ? null : request.GuestName?.Trim();
        }

        string? supporterComment = null;
        if (normalizedVisibility == DonationVisibilities.NameAndComment)
        {
            if (string.IsNullOrWhiteSpace(request.SupporterComment))
            {
                return DonatorResult<CheckoutSessionResponse>.Fail(
                    DonatorErrorKind.Validation,
                    "SupporterComment is required for NameAndComment visibility.");
            }
            supporterComment = request.SupporterComment.Trim();
        }

        var post = await _db.Posts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PostId, cancellationToken);

        if (post is null || !string.Equals(post.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.NotFound,
                "Active campaign post not found.");
        }

        if (post.Deadline.HasValue && post.Deadline.Value <= DateTimeOffset.UtcNow)
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                "Campaign deadline has passed.");
        }

        var creator = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == post.CreatorId, cancellationToken);

        if (creator is null || !string.Equals(creator.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                "Campaign creator does not have a verified payout account.");
        }

        var hasVerifiedPayout = string.Equals(creator.PayoutStatus, "Verified", StringComparison.OrdinalIgnoreCase) &&
                                !string.IsNullOrWhiteSpace(creator.PayoutAccountId);
        var allowDirectCardPayments = !_paymentGatewayOptions.UseSimulation &&
                                      !string.IsNullOrWhiteSpace(_paymentGatewayOptions.SecretKey) &&
                                      !_paymentGatewayOptions.UseDirectPayoutDestination;
        var canUseCard = hasVerifiedPayout || allowDirectCardPayments;
        var hasPaypalLink = !string.IsNullOrWhiteSpace(post.PaypalLink);
        var allowDirectPayPal = !_payPalOptions.UseSimulation &&
                                !string.IsNullOrWhiteSpace(_payPalOptions.ClientId) &&
                                !string.IsNullOrWhiteSpace(_payPalOptions.ClientSecret);
        var canUsePayPal = hasPaypalLink || allowDirectPayPal;
        var hasBankIban = !string.IsNullOrWhiteSpace(post.BankIban);
        var allowStripeBankTransfer = _pisOptions.UseStripe &&
                                      !_paymentGatewayOptions.UseSimulation &&
                                      !string.IsNullOrWhiteSpace(_paymentGatewayOptions.SecretKey);
        var canUseBankTransfer = hasBankIban || allowStripeBankTransfer;

        string resolvedMethod;
        if (string.IsNullOrWhiteSpace(request.PaymentMethod))
        {
            resolvedMethod = canUseCard
                ? PaymentMethods.Card
                : (canUsePayPal ? PaymentMethods.PayPal : PaymentMethods.BankTransferPis);
        }
        else if (string.Equals(request.PaymentMethod.Trim(), PaymentMethods.Card, StringComparison.OrdinalIgnoreCase))
        {
            resolvedMethod = PaymentMethods.Card;
        }
        else if (string.Equals(request.PaymentMethod.Trim(), PaymentMethods.PayPal, StringComparison.OrdinalIgnoreCase))
        {
            resolvedMethod = PaymentMethods.PayPal;
        }
        else if (string.Equals(request.PaymentMethod.Trim(), PaymentMethods.BankTransferPis, StringComparison.OrdinalIgnoreCase))
        {
            resolvedMethod = PaymentMethods.BankTransferPis;
        }
        else
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                "Unsupported payment method.");
        }

        if (resolvedMethod == PaymentMethods.Card && !canUseCard)
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                "Campaign creator does not have a verified payout account.");
        }

        if (resolvedMethod == PaymentMethods.PayPal && !canUsePayPal)
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                canUseCard || canUseBankTransfer
                    ? "Campaign does not have PayPal donations enabled."
                    : "Campaign creator does not have a verified payout account.");
        }

        if (resolvedMethod == PaymentMethods.BankTransferPis && !canUseBankTransfer)
        {
            return DonatorResult<CheckoutSessionResponse>.Fail(
                DonatorErrorKind.Validation,
                canUseCard || canUsePayPal
                    ? "Campaign does not have an IBAN configured for bank transfer."
                    : "Campaign creator does not have a verified payout account.");
        }

        var donationId = Guid.NewGuid();
        var session = resolvedMethod switch
        {
            PaymentMethods.Card => await _checkoutClient.CreateDirectPayoutSessionAsync(
                donationId,
                post.Id,
                request.Amount,
                post.Currency,
                creator.PayoutAccountId ?? string.Empty,
                cancellationToken),
            PaymentMethods.PayPal => await _payPalOrdersClient.CreateOrderAsync(
                donationId,
                post.Id,
                request.Amount,
                post.Currency,
                post.PaypalLink,
                cancellationToken),
            _ => await _pisInitiationClient.CreatePaymentInitiationAsync(
                donationId,
                post.Id,
                request.Amount,
                post.Currency,
                post.BankIban ?? string.Empty,
                creator.FullName,
                cancellationToken)
        };

        var donation = new Donation
        {
            Id = donationId,
            PostId = post.Id,
            DonorUserId = authenticatedUserId,
            GuestName = resolvedGuestName,
            GuestEmail = authenticatedUserId.HasValue ? null : resolvedGuestEmail,
            Amount = request.Amount,
            Currency = post.Currency,
            IsAnonymous = isAnonymous,
            SupporterComment = supporterComment,
            GatewayPaymentId = session.GatewayPaymentId,
            Status = DonationStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Donations.Add(donation);
        await _db.SaveChangesAsync(cancellationToken);

        return DonatorResult<CheckoutSessionResponse>.Ok(new CheckoutSessionResponse(
            donation.Id,
            donation.GatewayPaymentId,
            session.CheckoutUrl,
            session.ClientSecret,
            donation.Amount,
            donation.Currency,
            donation.Status,
            resolvedMethod));
    }

    public async Task<DonatorResult<CapturePayPalOrderResponse>> CapturePayPalOrderAsync(
        string orderId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            return DonatorResult<CapturePayPalOrderResponse>.Fail(
                DonatorErrorKind.Validation,
                "OrderId is required.");
        }

        var normalizedOrderId = orderId.Trim();
        var donation = await _db.Donations
            .FirstOrDefaultAsync(d => d.GatewayPaymentId == normalizedOrderId, cancellationToken);

        if (donation is null)
        {
            return DonatorResult<CapturePayPalOrderResponse>.Fail(
                DonatorErrorKind.NotFound,
                "Donation for PayPal order not found.");
        }

        if (donation.Status == DonationStatuses.Succeeded)
        {
            return DonatorResult<CapturePayPalOrderResponse>.Ok(
                new CapturePayPalOrderResponse(donation.Id, donation.PostId, donation.Status));
        }

        var captured = await _payPalOrdersClient.CaptureOrderAsync(normalizedOrderId, cancellationToken);
        if (!captured)
        {
            return DonatorResult<CapturePayPalOrderResponse>.Fail(
                DonatorErrorKind.Validation,
                "PayPal order capture was not completed.");
        }

        donation.Status = DonationStatuses.Succeeded;

        if (_outboxWriter is not null)
        {
            string? displayName = null;
            if (!donation.IsAnonymous)
            {
                if (donation.DonorUserId.HasValue)
                {
                    var donor = await _db.Users.AsNoTracking()
                        .FirstOrDefaultAsync(u => u.Id == donation.DonorUserId.Value, cancellationToken);
                    displayName = donor?.FullName ?? "Hawli Supporter";
                }
                else
                {
                    displayName = donation.GuestName;
                }
            }

            var visibility = donation.IsAnonymous
                ? DonationVisibilities.Secret
                : (!string.IsNullOrWhiteSpace(donation.SupporterComment)
                    ? DonationVisibilities.NameAndComment
                    : DonationVisibilities.NameOnly);

            var evt = new DonationSucceededEvent(
                Guid.NewGuid(),
                donation.Id,
                donation.PostId,
                donation.DonorUserId,
                donation.Amount,
                donation.Currency,
                visibility,
                displayName,
                donation.IsAnonymous ? null : donation.SupporterComment,
                DateTimeOffset.UtcNow);

            _outboxWriter.Stage(
                _db,
                HawliTopology.Exchanges.Events,
                HawliTopology.RoutingKeys.DonationSucceeded,
                evt,
                evt.MessageId);
        }

        await _db.SaveChangesAsync(cancellationToken);

        return DonatorResult<CapturePayPalOrderResponse>.Ok(
            new CapturePayPalOrderResponse(donation.Id, donation.PostId, donation.Status));
    }

    public async Task<IReadOnlyList<PublicDonationDto>> GetPublicPostDonationsAsync(
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var rows = await (
            from d in _db.Donations.AsNoTracking()
            join u in _db.Users.AsNoTracking() on d.DonorUserId equals u.Id into users
            from donor in users.DefaultIfEmpty()
            where d.PostId == postId && d.Status == DonationStatuses.Succeeded
            orderby d.CreatedAt descending
            select new
            {
                d.Id,
                d.Amount,
                d.Currency,
                d.IsAnonymous,
                d.SupporterComment,
                d.GuestName,
                DonorFullName = donor != null ? donor.FullName : null,
                d.CreatedAt
            }
        ).ToListAsync(cancellationToken);

        return rows.Select(r => new PublicDonationDto(
            r.Id,
            r.IsAnonymous
                ? "Anonymous Supporter"
                : (r.DonorFullName ?? r.GuestName ?? "Supporter"),
            r.Amount,
            r.Currency,
            r.IsAnonymous,
            r.IsAnonymous ? null : r.SupporterComment,
            r.CreatedAt)).ToList();
    }

    public async Task<IReadOnlyList<MyDonationDto>> GetMyDonationsAsync(
        Guid donorUserId,
        CancellationToken cancellationToken = default)
    {
        return await (
            from d in _db.Donations.AsNoTracking()
            join p in _db.Posts.AsNoTracking() on d.PostId equals p.Id into posts
            from post in posts.DefaultIfEmpty()
            where d.DonorUserId == donorUserId
            orderby d.CreatedAt descending
            select new MyDonationDto(
                d.Id,
                d.PostId,
                post != null ? post.Title : null,
                d.Amount,
                d.Currency,
                d.IsAnonymous,
                d.SupporterComment,
                d.Status,
                d.CreatedAt)
        ).ToListAsync(cancellationToken);
    }
}
