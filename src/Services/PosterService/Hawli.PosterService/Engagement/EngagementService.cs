using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Campaigns;
using Hawli.PosterService.Domain;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.PosterService.Engagement;

public sealed class EngagementService
{
    private readonly PosterDbContext _db;
    private readonly IOutboxWriter _outboxWriter;

    public EngagementService(PosterDbContext db, IOutboxWriter outboxWriter)
    {
        _db = db;
        _outboxWriter = outboxWriter;
    }

    public async Task<CampaignResult<IReadOnlyList<CommentDto>>> GetCommentsAsync(
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var postExists = await _db.Posts.AsNoTracking()
            .AnyAsync(p => p.Id == postId && p.Status != PostStatuses.Deleted, cancellationToken);
        if (!postExists)
        {
            return CampaignResult<IReadOnlyList<CommentDto>>.Fail(CampaignErrorKind.NotFound, "Campaign post not found.");
        }

        var rows = await (
            from c in _db.Comments.AsNoTracking()
            join u in _db.CreatorUsers.AsNoTracking() on c.AuthorId equals u.Id into users
            from author in users.DefaultIfEmpty()
            where c.PostId == postId && !c.IsDeleted
            orderby c.CreatedAt
            select new CommentDto(
                c.Id,
                c.PostId,
                c.AuthorId,
                c.AuthorId != null ? (author != null ? author.FullName : "Hawli User") : (c.GuestName ?? "Supporter"),
                c.DonationId != null,
                c.Content,
                c.CreatedAt)
        ).ToListAsync(cancellationToken);

        return CampaignResult<IReadOnlyList<CommentDto>>.Ok(rows);
    }

    public async Task<CampaignResult<CommentDto>> AddCommentAsync(
        Guid postId,
        Guid authorUserId,
        CreateCommentRequest request,
        CancellationToken cancellationToken = default)
    {
        var author = await _db.CreatorUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == authorUserId, cancellationToken);
        if (author is not null && string.Equals(author.Status, "Banned", StringComparison.OrdinalIgnoreCase))
        {
            return CampaignResult<CommentDto>.Fail(CampaignErrorKind.Forbidden, "Banned accounts cannot comment.");
        }

        var post = await _db.Posts.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == postId && p.Status != PostStatuses.Deleted, cancellationToken);
        if (post is null)
        {
            return CampaignResult<CommentDto>.Fail(CampaignErrorKind.NotFound, "Campaign post not found.");
        }

        var now = DateTimeOffset.UtcNow;
        var comment = new Comment
        {
            Id = Guid.NewGuid(),
            PostId = postId,
            AuthorId = authorUserId,
            Content = request.Content.Trim(),
            IsDeleted = false,
            CreatedAt = now
        };

        _db.Comments.Add(comment);

        var evt = new CommentCreatedEvent(
            Guid.NewGuid(),
            comment.Id,
            postId,
            authorUserId,
            post.CreatorId,
            now);

        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.CommentCreated, evt, evt.MessageId);
        await _db.SaveChangesAsync(cancellationToken);

        return CampaignResult<CommentDto>.Ok(new CommentDto(
            comment.Id,
            comment.PostId,
            comment.AuthorId,
            author?.FullName ?? "Hawli User",
            false,
            comment.Content,
            comment.CreatedAt));
    }

    public async Task<CampaignResult<bool>> DeleteCommentAsync(
        Guid commentId,
        Guid currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var comment = await _db.Comments.FirstOrDefaultAsync(c => c.Id == commentId && !c.IsDeleted, cancellationToken);
        if (comment is null)
        {
            return CampaignResult<bool>.Fail(CampaignErrorKind.NotFound, "Comment not found.");
        }

        if (!isAdmin && comment.AuthorId != currentUserId)
        {
            return CampaignResult<bool>.Fail(CampaignErrorKind.Forbidden, "You can only delete your own comments.");
        }

        comment.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
        return CampaignResult<bool>.Ok(true);
    }

    public async Task<CampaignResult<SharePostResponse>> SharePostAsync(
        Guid postId,
        Guid userId,
        SharePostRequest? request,
        CancellationToken cancellationToken = default)
    {
        var post = await _db.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.Status != PostStatuses.Deleted, cancellationToken);
        if (post is null)
        {
            return CampaignResult<SharePostResponse>.Fail(CampaignErrorKind.NotFound, "Campaign post not found.");
        }

        var channel = string.IsNullOrWhiteSpace(request?.Channel) ? "Link" : request.Channel.Trim();
        _db.PostShares.Add(new PostShare
        {
            Id = Guid.NewGuid(),
            PostId = postId,
            UserId = userId,
            Channel = channel,
            CreatedAt = DateTimeOffset.UtcNow
        });

        post.ShareCount += 1;
        await _db.SaveChangesAsync(cancellationToken);

        return CampaignResult<SharePostResponse>.Ok(new SharePostResponse(post.Id, post.ShareCount));
    }
}
