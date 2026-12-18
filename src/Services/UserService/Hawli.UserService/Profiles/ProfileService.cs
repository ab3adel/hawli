using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.UserService.Profiles;

public enum ProfileErrorKind
{
    NotFound,
    Validation,
    Forbidden
}

public sealed record ProfileResult<T>(bool Succeeded, T? Value, ProfileErrorKind? ErrorKind, string? ErrorMessage)
{
    public static ProfileResult<T> Ok(T value) => new(true, value, null, null);
    public static ProfileResult<T> Fail(ProfileErrorKind kind, string message) => new(false, default, kind, message);
}

public sealed class ProfileService
{
    private readonly UserDbContext _db;

    public ProfileService(UserDbContext db)
    {
        _db = db;
    }

    public async Task<ProfileResult<PublicProfileDto>> GetPublicProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.SocialLinks)
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null || user.Status == UserStatuses.Banned)
        {
            return ProfileResult<PublicProfileDto>.Fail(ProfileErrorKind.NotFound, "User not found.");
        }

        var isVerifiedCharity = user.UserType == UserTypes.Charity && user.CharityStatus == CharityStatuses.Approved;
        var dto = new PublicProfileDto(
            user.Id,
            user.FullName,
            user.Bio,
            user.ContactPhone,
            user.ContactEmail,
            user.UserType == UserTypes.Individual ? user.StudyInfo : null,
            user.UserType,
            isVerifiedCharity,
            user.UserType == UserTypes.Charity ? user.CharityStatus : null,
            isVerifiedCharity ? user.FollowerCount : null,
            user.PaypalLink,
            user.BankIban,
            user.BankDetails,
            user.SocialLinks.Select(s => new SocialLinkDto(s.Platform, s.Url)).ToList(),
            user.CreatedAt);

        return ProfileResult<PublicProfileDto>.Ok(dto);
    }

    public async Task<ProfileResult<MyProfileDto>> GetMyProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.SocialLinks)
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return ProfileResult<MyProfileDto>.Fail(ProfileErrorKind.NotFound, "User not found.");
        }

        return ProfileResult<MyProfileDto>.Ok(ToMyProfileDto(user));
    }

    public async Task<ProfileResult<MyProfileDto>> UpdateMyProfileAsync(
        Guid userId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.SocialLinks)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return ProfileResult<MyProfileDto>.Fail(ProfileErrorKind.NotFound, "User not found.");
        }

        if (user.Status == UserStatuses.Banned)
        {
            return ProfileResult<MyProfileDto>.Fail(ProfileErrorKind.Forbidden, "Banned accounts cannot update profiles.");
        }

        if (!string.IsNullOrWhiteSpace(request.PaypalLink))
        {
            if (!Uri.TryCreate(request.PaypalLink.Trim(), UriKind.Absolute, out var paypalUri) ||
                (paypalUri.Scheme != Uri.UriSchemeHttp && paypalUri.Scheme != Uri.UriSchemeHttps))
            {
                return ProfileResult<MyProfileDto>.Fail(
                    ProfileErrorKind.Validation,
                    "PaypalLink must be a valid HTTP/HTTPS URL.");
            }
        }

        user.FullName = request.FullName.Trim();
        user.Bio = request.Bio?.Trim();
        user.ContactPhone = request.ContactPhone?.Trim();
        user.ContactEmail = request.ContactEmail?.Trim();
        user.StudyInfo = user.UserType == UserTypes.Individual ? request.StudyInfo?.Trim() : null;
        user.PaypalLink = string.IsNullOrWhiteSpace(request.PaypalLink) ? null : request.PaypalLink.Trim();
        user.BankIban = string.IsNullOrWhiteSpace(request.BankIban) ? null : request.BankIban.Replace(" ", "").Trim().ToUpperInvariant();
        user.BankDetails = string.IsNullOrWhiteSpace(request.BankDetails) ? null : request.BankDetails.Trim();

        await _db.SaveChangesAsync(cancellationToken);
        return ProfileResult<MyProfileDto>.Ok(ToMyProfileDto(user));
    }

    public async Task<ProfileResult<IReadOnlyList<SocialLinkDto>>> UpdateSocialLinksAsync(
        Guid userId,
        UpdateSocialLinksRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.SocialLinks)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return ProfileResult<IReadOnlyList<SocialLinkDto>>.Fail(ProfileErrorKind.NotFound, "User not found.");
        }

        if (user.Status == UserStatuses.Banned)
        {
            return ProfileResult<IReadOnlyList<SocialLinkDto>>.Fail(ProfileErrorKind.Forbidden, "Banned accounts cannot update social links.");
        }

        foreach (var link in request.SocialLinks)
        {
            if (!SocialPlatforms.Allowed.Contains(link.Platform))
            {
                return ProfileResult<IReadOnlyList<SocialLinkDto>>.Fail(
                    ProfileErrorKind.Validation,
                    $"Unsupported social platform '{link.Platform}'.");
            }

            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return ProfileResult<IReadOnlyList<SocialLinkDto>>.Fail(
                    ProfileErrorKind.Validation,
                    $"Invalid HTTP/HTTPS URL '{link.Url}'.");
            }
        }

        _db.SocialLinks.RemoveRange(user.SocialLinks);
        var updatedLinks = request.SocialLinks.Select(link => new UserSocialLink
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Platform = SocialPlatforms.Allowed.First(p => p.Equals(link.Platform, StringComparison.OrdinalIgnoreCase)),
            Url = link.Url.Trim()
        }).ToList();

        await _db.SocialLinks.AddRangeAsync(updatedLinks, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var result = updatedLinks.Select(s => new SocialLinkDto(s.Platform, s.Url)).ToList();
        return ProfileResult<IReadOnlyList<SocialLinkDto>>.Ok(result);
    }

    private static MyProfileDto ToMyProfileDto(User user) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.Bio,
        user.ContactPhone,
        user.ContactEmail,
        user.UserType == UserTypes.Individual ? user.StudyInfo : null,
        user.Role,
        user.UserType,
        user.UserType == UserTypes.Charity && user.CharityStatus == CharityStatuses.Approved,
        user.CharityStatus,
        user.FollowerCount,
        user.Status,
        user.PayoutAccountId,
        user.PayoutStatus,
        user.PaypalLink,
        user.BankIban,
        user.BankDetails,
        user.SocialLinks.Select(s => new SocialLinkDto(s.Platform, s.Url)).ToList(),
        user.CreatedAt);
}
