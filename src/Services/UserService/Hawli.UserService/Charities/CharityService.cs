using Hawli.UserService.Domain;
using Hawli.UserService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.UserService.Charities;

public enum CharityErrorKind
{
    NotFound,
    Validation,
    Forbidden
}

public sealed record CharityResult<T>(bool Succeeded, T? Value, CharityErrorKind? ErrorKind, string? ErrorMessage)
{
    public static CharityResult<T> Ok(T value) => new(true, value, null, null);
    public static CharityResult<T> Fail(CharityErrorKind kind, string message) => new(false, default, kind, message);
}

public sealed class CharityService
{
    private static readonly HashSet<string> AllowedDocumentMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "image/jpeg",
        "image/png"
    };

    private readonly UserDbContext _db;
    private readonly IPrivateStorageClient _storageClient;

    public CharityService(UserDbContext db, IPrivateStorageClient storageClient)
    {
        _db = db;
        _storageClient = storageClient;
    }

    public async Task<CharityResult<DocumentUploadUrlResponse>> CreateDocumentUploadUrlAsync(
        Guid charityUserId,
        DocumentUploadUrlRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == charityUserId, cancellationToken);
        if (user is null)
        {
            return CharityResult<DocumentUploadUrlResponse>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (user.Status == UserStatuses.Banned || user.UserType != UserTypes.Charity)
        {
            return CharityResult<DocumentUploadUrlResponse>.Fail(
                CharityErrorKind.Forbidden,
                "Only active Charity accounts can upload verification documents.");
        }

        if (!AllowedDocumentMimeTypes.Contains(request.ContentType.Trim()))
        {
            return CharityResult<DocumentUploadUrlResponse>.Fail(
                CharityErrorKind.Validation,
                "Unsupported document MIME type. Allowed: application/pdf, image/jpeg, image/png.");
        }

        var (uploadUrl, storageKey, expiresAt) = _storageClient.CreatePresignedPutUrl(
            charityUserId,
            request.FileName,
            request.ContentType.Trim());

        return CharityResult<DocumentUploadUrlResponse>.Ok(
            new DocumentUploadUrlResponse(uploadUrl, storageKey, expiresAt));
    }

    public async Task<CharityResult<CharityDocumentDto>> SubmitDocumentAsync(
        Guid charityUserId,
        SubmitCharityDocumentRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == charityUserId, cancellationToken);
        if (user is null)
        {
            return CharityResult<CharityDocumentDto>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (user.Status == UserStatuses.Banned || user.UserType != UserTypes.Charity)
        {
            return CharityResult<CharityDocumentDto>.Fail(
                CharityErrorKind.Forbidden,
                "Only active Charity accounts can submit verification documents.");
        }

        if (!CharityDocumentTypes.Allowed.Contains(request.DocumentType.Trim()))
        {
            return CharityResult<CharityDocumentDto>.Fail(
                CharityErrorKind.Validation,
                "DocumentType must be Registration, Authorization, TaxExempt, or Other.");
        }

        var expectedPrefix = $"charities/{charityUserId:D}/";
        if (!request.StorageKey.StartsWith(expectedPrefix, StringComparison.Ordinal))
        {
            return CharityResult<CharityDocumentDto>.Fail(
                CharityErrorKind.Validation,
                "StorageKey must belong to the authenticated charity.");
        }

        var normalizedType = CharityDocumentTypes.Allowed.First(
            t => t.Equals(request.DocumentType.Trim(), StringComparison.OrdinalIgnoreCase));

        var doc = new CharityDocument
        {
            Id = Guid.NewGuid(),
            CharityUserId = charityUserId,
            DocumentType = normalizedType,
            StorageKey = request.StorageKey.Trim(),
            Status = CharityDocumentStatuses.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.CharityDocuments.Add(doc);

        if (user.CharityStatus == CharityStatuses.Rejected)
        {
            user.CharityStatus = CharityStatuses.Pending;
        }

        await _db.SaveChangesAsync(cancellationToken);

        return CharityResult<CharityDocumentDto>.Ok(ToDto(doc));
    }

    public async Task<CharityResult<IReadOnlyList<CharityDocumentDto>>> GetMyDocumentsAsync(
        Guid charityUserId,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == charityUserId, cancellationToken);
        if (user is null)
        {
            return CharityResult<IReadOnlyList<CharityDocumentDto>>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (user.UserType != UserTypes.Charity)
        {
            return CharityResult<IReadOnlyList<CharityDocumentDto>>.Fail(
                CharityErrorKind.Forbidden,
                "Only Charity accounts have verification documents.");
        }

        var docs = await _db.CharityDocuments
            .AsNoTracking()
            .Where(d => d.CharityUserId == charityUserId)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(cancellationToken);

        return CharityResult<IReadOnlyList<CharityDocumentDto>>.Ok(docs.Select(ToDto).ToList());
    }

    public async Task<IReadOnlyList<ApprovedCharityDto>> ListApprovedCharitiesAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Users
            .AsNoTracking()
            .Where(u => u.UserType == UserTypes.Charity &&
                        u.CharityStatus == CharityStatuses.Approved &&
                        u.Status == UserStatuses.Active)
            .OrderByDescending(u => u.FollowerCount)
            .ThenBy(u => u.FullName)
            .Select(u => new ApprovedCharityDto(
                u.Id,
                u.FullName,
                u.Bio,
                u.FollowerCount,
                true,
                u.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<CharityResult<bool>> FollowCharityAsync(
        Guid followerUserId,
        Guid charityId,
        CancellationToken cancellationToken = default)
    {
        var follower = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == followerUserId, cancellationToken);
        if (follower is null)
        {
            return CharityResult<bool>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (follower.Status == UserStatuses.Banned || follower.UserType != UserTypes.Individual)
        {
            return CharityResult<bool>.Fail(
                CharityErrorKind.Forbidden,
                "Only active Individual accounts can follow Approved Charities.");
        }

        var charity = await _db.Users.FirstOrDefaultAsync(u => u.Id == charityId, cancellationToken);
        if (charity is null ||
            charity.UserType != UserTypes.Charity ||
            charity.CharityStatus != CharityStatuses.Approved ||
            charity.Status != UserStatuses.Active)
        {
            return CharityResult<bool>.Fail(CharityErrorKind.NotFound, "Approved charity not found.");
        }

        var alreadyFollowing = await _db.CharityFollowers.AnyAsync(
            f => f.FollowerUserId == followerUserId && f.CharityUserId == charityId,
            cancellationToken);

        if (!alreadyFollowing)
        {
            _db.CharityFollowers.Add(new CharityFollower
            {
                FollowerUserId = followerUserId,
                CharityUserId = charityId,
                CreatedAt = DateTimeOffset.UtcNow
            });
            charity.FollowerCount += 1;
            await _db.SaveChangesAsync(cancellationToken);
        }

        return CharityResult<bool>.Ok(true);
    }

    public async Task<CharityResult<bool>> UnfollowCharityAsync(
        Guid followerUserId,
        Guid charityId,
        CancellationToken cancellationToken = default)
    {
        var follower = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == followerUserId, cancellationToken);
        if (follower is null)
        {
            return CharityResult<bool>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (follower.Status == UserStatuses.Banned || follower.UserType != UserTypes.Individual)
        {
            return CharityResult<bool>.Fail(
                CharityErrorKind.Forbidden,
                "Only active Individual accounts can unfollow Charities.");
        }

        var existing = await _db.CharityFollowers.FirstOrDefaultAsync(
            f => f.FollowerUserId == followerUserId && f.CharityUserId == charityId,
            cancellationToken);

        if (existing is not null)
        {
            _db.CharityFollowers.Remove(existing);
            var charity = await _db.Users.FirstOrDefaultAsync(u => u.Id == charityId, cancellationToken);
            if (charity is not null && charity.FollowerCount > 0)
            {
                charity.FollowerCount -= 1;
            }
            await _db.SaveChangesAsync(cancellationToken);
        }

        return CharityResult<bool>.Ok(true);
    }

    public async Task<CharityResult<IReadOnlyList<ApprovedCharityDto>>> GetFollowedCharitiesAsync(
        Guid followerUserId,
        CancellationToken cancellationToken = default)
    {
        var follower = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == followerUserId, cancellationToken);
        if (follower is null)
        {
            return CharityResult<IReadOnlyList<ApprovedCharityDto>>.Fail(CharityErrorKind.NotFound, "User not found.");
        }

        if (follower.UserType != UserTypes.Individual)
        {
            return CharityResult<IReadOnlyList<ApprovedCharityDto>>.Fail(
                CharityErrorKind.Forbidden,
                "Only Individual accounts can follow Charities.");
        }

        var charities = await (
            from f in _db.CharityFollowers.AsNoTracking()
            join c in _db.Users.AsNoTracking() on f.CharityUserId equals c.Id
            where f.FollowerUserId == followerUserId && c.Status == UserStatuses.Active
            orderby f.CreatedAt descending
            select new ApprovedCharityDto(
                c.Id,
                c.FullName,
                c.Bio,
                c.FollowerCount,
                c.CharityStatus == CharityStatuses.Approved,
                c.CreatedAt)
        ).ToListAsync(cancellationToken);

        return CharityResult<IReadOnlyList<ApprovedCharityDto>>.Ok(charities);
    }

    private static CharityDocumentDto ToDto(CharityDocument doc) => new(
        doc.Id,
        doc.DocumentType,
        doc.StorageKey,
        doc.Status,
        doc.RejectionReason,
        doc.CreatedAt);
}
