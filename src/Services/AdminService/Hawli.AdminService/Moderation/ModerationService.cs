using Hawli.AdminService.Domain;
using Hawli.AdminService.Persistence;
using Hawli.AdminService.ReportsAndIssues;
using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.AdminService.Moderation;

public sealed class ModerationService
{
    private readonly AdminDbContext _db;
    private readonly IOutboxWriter _outboxWriter;
    private readonly IAdminDocumentStorageClient _storageClient;

    public ModerationService(
        AdminDbContext db,
        IOutboxWriter outboxWriter,
        IAdminDocumentStorageClient storageClient)
    {
        _db = db;
        _outboxWriter = outboxWriter;
        _storageClient = storageClient;
    }

    public async Task<IReadOnlyList<PendingCharityDto>> GetPendingCharitiesAsync(CancellationToken cancellationToken = default)
    {
        var pendingCharities = await _db.Users
            .AsNoTracking()
            .Where(u => u.UserType == "Charity" && u.CharityStatus == "Pending")
            .OrderBy(u => u.CreatedAt)
            .ToListAsync(cancellationToken);

        var charityIds = pendingCharities.Select(c => c.Id).ToList();
        var docs = await _db.CharityDocuments
            .AsNoTracking()
            .Where(d => charityIds.Contains(d.CharityUserId))
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(cancellationToken);

        var docsByCharity = docs.GroupBy(d => d.CharityUserId).ToDictionary(g => g.Key, g => g.ToList());

        return pendingCharities.Select(c => new PendingCharityDto(
            c.Id,
            c.Email,
            c.FullName,
            c.CharityStatus ?? "Pending",
            c.CreatedAt,
            docsByCharity.TryGetValue(c.Id, out var list)
                ? list.Select(d => new CharityDocumentReviewDto(
                    d.Id,
                    d.DocumentType,
                    d.Status,
                    _storageClient.CreatePresignedGetUrl(d.StorageKey),
                    d.CreatedAt)).ToList()
                : [])).ToList();
    }

    public async Task<AdminResult<bool>> ApproveCharityAsync(Guid charityId, Guid adminId, CancellationToken cancellationToken = default)
    {
        var charity = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == charityId && u.UserType == "Charity", cancellationToken);
        if (charity is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "Charity account not found.");
        }

        var now = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.ApproveCharity,
            TargetType = "Charity",
            TargetId = charityId,
            Reason = "Approved",
            CreatedAt = now
        });

        var evt = new CharityApprovedEvent(Guid.NewGuid(), charityId, adminId, now);
        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.CharityApproved, evt, evt.MessageId);

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<AdminResult<bool>> RejectCharityAsync(
        Guid charityId,
        Guid adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AdminResult<bool>.Fail(AdminErrorKind.Validation, "Rejection reason is required.");
        }

        var charity = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == charityId && u.UserType == "Charity", cancellationToken);
        if (charity is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "Charity account not found.");
        }

        var trimmedReason = reason.Trim();
        var now = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.RejectCharity,
            TargetType = "Charity",
            TargetId = charityId,
            Reason = trimmedReason,
            CreatedAt = now
        });

        var evt = new CharityRejectedEvent(Guid.NewGuid(), charityId, adminId, trimmedReason, now);
        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.CharityRejected, evt, evt.MessageId);

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<AdminResult<bool>> DeletePostAsync(
        Guid postId,
        Guid adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AdminResult<bool>.Fail(AdminErrorKind.Validation, "Moderation reason is required.");
        }

        var post = await _db.Posts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == postId, cancellationToken);
        if (post is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "Post not found.");
        }

        var trimmedReason = reason.Trim();
        var now = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.DeletePost,
            TargetType = "Post",
            TargetId = postId,
            Reason = trimmedReason,
            CreatedAt = now
        });

        var evt = new PostDeletedByAdminEvent(Guid.NewGuid(), postId, post.CreatorId, adminId, trimmedReason, now);
        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.PostDeleted, evt, evt.MessageId);

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<AdminResult<bool>> DeleteCommentAsync(
        Guid commentId,
        Guid adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AdminResult<bool>.Fail(AdminErrorKind.Validation, "Moderation reason is required.");
        }

        var comment = await _db.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == commentId, cancellationToken);
        if (comment is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "Comment not found.");
        }

        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.DeleteComment,
            TargetType = "Comment",
            TargetId = commentId,
            Reason = reason.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<AdminResult<bool>> BanUserAsync(
        Guid userId,
        Guid adminId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return AdminResult<bool>.Fail(AdminErrorKind.Validation, "Ban reason is required.");
        }

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "User not found.");
        }

        var trimmedReason = reason.Trim();
        var now = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.BanUser,
            TargetType = "User",
            TargetId = userId,
            Reason = trimmedReason,
            CreatedAt = now
        });

        var evt = new UserBannedEvent(Guid.NewGuid(), userId, adminId, trimmedReason, now);
        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.UserBanned, evt, evt.MessageId);

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<AdminResult<bool>> UnbanUserAsync(
        Guid userId,
        Guid adminId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return AdminResult<bool>.Fail(AdminErrorKind.NotFound, "User not found.");
        }

        var now = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AdminAuditLog
        {
            Id = Guid.NewGuid(),
            AdminId = adminId,
            Action = AdminActions.UnbanUser,
            TargetType = "User",
            TargetId = userId,
            Reason = reason?.Trim() ?? "Unbanned",
            CreatedAt = now
        });

        var evt = new UserUnbannedEvent(Guid.NewGuid(), userId, adminId, now);
        _outboxWriter.Stage(_db, HawliTopology.Exchanges.Events, HawliTopology.RoutingKeys.UserUnbanned, evt, evt.MessageId);

        await _db.SaveChangesAsync(cancellationToken);
        return AdminResult<bool>.Ok(true);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(int take = 50, CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 200);
        return await _db.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(take)
            .Select(a => new AuditLogDto(a.Id, a.AdminId, a.Action, a.TargetType, a.TargetId, a.Reason, a.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
