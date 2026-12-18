using System.ComponentModel.DataAnnotations;

namespace Hawli.DonatorService.Checkout;

public static class PaymentMethods
{
    public const string Card = "Card";
    public const string PayPal = "PayPal";
    public const string BankTransferPis = "BankTransferPis";
}

public sealed record CreateCheckoutRequest(
    [Required] Guid PostId,
    [Range(1, 10_000_000)] decimal Amount,
    [Required] string Visibility,
    [MaxLength(150)] string? GuestName = null,
    [EmailAddress, MaxLength(256)] string? GuestEmail = null,
    [MaxLength(1000)] string? SupporterComment = null,
    [MaxLength(32)] string? PaymentMethod = null);

public sealed record CheckoutSessionResponse(
    Guid DonationId,
    string GatewayPaymentId,
    string CheckoutUrl,
    string ClientSecret,
    decimal Amount,
    string Currency,
    string Status,
    string PaymentMethod = PaymentMethods.Card);

public sealed record CapturePayPalOrderRequest(
    [Required, MaxLength(128)] string OrderId);

public sealed record CapturePayPalOrderResponse(
    Guid DonationId,
    Guid PostId,
    string Status);

public sealed record PublicDonationDto(
    Guid Id,
    string DonorDisplayName,
    decimal Amount,
    string Currency,
    bool IsAnonymous,
    string? SupporterComment,
    DateTimeOffset CreatedAt);

public sealed record MyDonationDto(
    Guid Id,
    Guid PostId,
    string? PostTitle,
    decimal Amount,
    string Currency,
    bool IsAnonymous,
    string? SupporterComment,
    string Status,
    DateTimeOffset CreatedAt);
