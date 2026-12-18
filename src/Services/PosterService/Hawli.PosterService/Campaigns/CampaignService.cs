using Hawli.PosterService.Domain;
using Hawli.PosterService.Media;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.PosterService.Campaigns;

public enum CampaignErrorKind
{
    NotFound,
    Validation,
    Forbidden
}

public sealed record CampaignResult<T>(bool Succeeded, T? Value, CampaignErrorKind? ErrorKind, string? ErrorMessage)
{
    public static CampaignResult<T> Ok(T value) => new(true, value, null, null);
    public static CampaignResult<T> Fail(CampaignErrorKind kind, string message) => new(false, default, kind, message);
}

public sealed class CampaignService
{
    private readonly PosterDbContext _db;
    private readonly IMediaStorageClient? _mediaStorage;

    public CampaignService(PosterDbContext db, IMediaStorageClient? mediaStorage = null)
    {
        _db = db;
        _mediaStorage = mediaStorage;
    }

    public async Task<PagedPostsResponse> GetFeedAsync(
        string? query,
        string? sort,
        Guid? creatorId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var postsQuery =
            from p in _db.Posts.Include(x => x.Media).AsNoTracking()
            join u in _db.CreatorUsers.AsNoTracking() on p.CreatorId equals u.Id into users
            from creator in users.DefaultIfEmpty()
            where p.Status == PostStatuses.Active
            select new { Post = p, Creator = creator };

        if (creatorId.HasValue)
        {
            postsQuery = postsQuery.Where(x => x.Post.CreatorId == creatorId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            postsQuery = postsQuery.Where(x =>
                (x.Post.Title != null && x.Post.Title.ToLower().Contains(term)) ||
                x.Post.Description.ToLower().Contains(term));
        }

        var ordered = string.Equals(sort, "urgent", StringComparison.OrdinalIgnoreCase)
            ? postsQuery
                .OrderBy(x => x.Post.Deadline == null)
                .ThenBy(x => x.Post.Deadline)
                .ThenByDescending(x => x.Post.CreatedAt)
            : postsQuery.OrderByDescending(x => x.Post.CreatedAt);

        var totalCount = await ordered.CountAsync(cancellationToken);
        var rows = await ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => ToDto(r.Post, r.Creator)).ToList();
        return new PagedPostsResponse(items, totalCount, page, pageSize);
    }

    public async Task<CampaignResult<PagedPostsResponse>> GetFollowingFeedAsync(
        Guid followerUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.CreatorUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == followerUserId, cancellationToken);
        if (user is not null && !string.Equals(user.UserType, "Individual", StringComparison.OrdinalIgnoreCase))
        {
            return CampaignResult<PagedPostsResponse>.Fail(
                CampaignErrorKind.Forbidden,
                "Only Individual accounts have an Affiliated Charities feed.");
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query =
            from p in _db.Posts.Include(x => x.Media).AsNoTracking()
            join f in _db.CharityFollowers.AsNoTracking() on p.CreatorId equals f.CharityUserId
            join u in _db.CreatorUsers.AsNoTracking() on p.CreatorId equals u.Id into users
            from creator in users.DefaultIfEmpty()
            where f.FollowerUserId == followerUserId && p.Status == PostStatuses.Active
            orderby p.CreatedAt descending
            select new { Post = p, Creator = creator };

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => ToDto(r.Post, r.Creator)).ToList();
        return CampaignResult<PagedPostsResponse>.Ok(new PagedPostsResponse(items, totalCount, page, pageSize));
    }

    public async Task<CampaignResult<PostSummaryDto>> GetPostByIdAsync(Guid postId, CancellationToken cancellationToken = default)
    {
        var row = await (
            from p in _db.Posts.Include(x => x.Media).AsNoTracking()
            join u in _db.CreatorUsers.AsNoTracking() on p.CreatorId equals u.Id into users
            from creator in users.DefaultIfEmpty()
            where p.Id == postId && p.Status != PostStatuses.Deleted
            select new { Post = p, Creator = creator }
        ).FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return CampaignResult<PostSummaryDto>.Fail(CampaignErrorKind.NotFound, "Campaign post not found.");
        }

        return CampaignResult<PostSummaryDto>.Ok(ToDto(row.Post, row.Creator));
    }

    public async Task<CampaignResult<PostSummaryDto>> UpdatePostAsync(
        Guid postId,
        Guid currentUserId,
        UpdatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts.Include(x => x.Media).FirstOrDefaultAsync(p => p.Id == postId, cancellationToken);
        if (post is null || post.Status == PostStatuses.Deleted)
        {
            return CampaignResult<PostSummaryDto>.Fail(CampaignErrorKind.NotFound, "Campaign post not found.");
        }

        if (post.CreatorId != currentUserId)
        {
            return CampaignResult<PostSummaryDto>.Fail(CampaignErrorKind.Forbidden, "Only the campaign creator can update this post.");
        }

        if (request.GoalAmount.HasValue)
        {
            if (request.GoalAmount.Value < post.RaisedAmount)
            {
                return CampaignResult<PostSummaryDto>.Fail(
                    CampaignErrorKind.Validation,
                    "GoalAmount cannot be lowered below the current RaisedAmount.");
            }
            post.GoalAmount = request.GoalAmount.Value;
        }

        if (request.Deadline.HasValue && request.Deadline.Value <= DateTimeOffset.UtcNow)
        {
            return CampaignResult<PostSummaryDto>.Fail(CampaignErrorKind.Validation, "Deadline must be in the future.");
        }

        post.Title = request.Title?.Trim();
        post.Description = request.Description.Trim();
        if (request.Deadline.HasValue)
        {
            post.Deadline = request.Deadline;
        }

        if (request.CloseEarly && post.Status == PostStatuses.Active)
        {
            post.Status = PostStatuses.Closed;
        }

        if (request.PaypalLink is not null)
        {
            post.PaypalLink = string.IsNullOrWhiteSpace(request.PaypalLink) ? null : request.PaypalLink.Trim();
        }
        if (request.BankIban is not null)
        {
            post.BankIban = string.IsNullOrWhiteSpace(request.BankIban) ? null : request.BankIban.Replace(" ", "").Trim().ToUpperInvariant();
        }
        if (request.BankDetails is not null)
        {
            post.BankDetails = string.IsNullOrWhiteSpace(request.BankDetails) ? null : request.BankDetails.Trim();
        }

        await _db.SaveChangesAsync(cancellationToken);
        var creator = await _db.CreatorUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == post.CreatorId, cancellationToken);
        return CampaignResult<PostSummaryDto>.Ok(ToDto(post, creator));
    }

    private PostSummaryDto ToDto(Post post, CreatorUserReadModel? creator)
    {
        var creatorType = creator?.UserType ?? "Individual";
        var isVerifiedCharity = string.Equals(creatorType, "Charity", StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(creator?.CharityStatus, "Approved", StringComparison.OrdinalIgnoreCase);
        var hasVerifiedPayout = string.Equals(creator?.PayoutStatus, "Verified", StringComparison.OrdinalIgnoreCase);

        return new PostSummaryDto(
            post.Id,
            post.CreatorId,
            creator?.FullName ?? "Hawli Creator",
            creatorType,
            isVerifiedCharity,
            post.Title,
            post.Description,
            post.GoalAmount,
            post.RaisedAmount,
            post.Currency,
            post.DonorCount,
            post.ShareCount,
            post.Deadline,
            post.Status,
            hasVerifiedPayout,
            post.PaypalLink,
            post.BankIban,
            post.BankDetails,
            post.Media.OrderBy(m => m.SortOrder).Select(m => new PostMediaDto(
                m.Id,
                m.MediaType,
                m.StorageKey,
                !string.IsNullOrWhiteSpace(m.StorageKey) && _mediaStorage is not null
                    ? _mediaStorage.BuildPublicUrl(m.StorageKey)
                    : m.Url,
                m.SortOrder)).ToList(),
            post.CreatedAt);
    }
}
