using Hawli.PosterService.Domain;
using Hawli.PosterService.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.PosterService.Campaigns;

/// <summary>
/// Periodically marks <c>Active</c> posts with a non-null passed <c>deadline</c> as <c>Completed</c>.
/// </summary>
public sealed class PostExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PostExpirationWorker> _logger;

    public PostExpirationWorker(IServiceScopeFactory scopeFactory, ILogger<PostExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExpireDuePostsAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Error expiring due campaign posts.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    public async Task<int> ExpireDuePostsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosterDbContext>();

        var duePosts = await db.Posts
            .Where(p => p.Status == PostStatuses.Active && p.Deadline != null && p.Deadline <= now)
            .ToListAsync(cancellationToken);

        if (duePosts.Count == 0)
        {
            return 0;
        }

        foreach (var post in duePosts)
        {
            post.Status = PostStatuses.Completed;
        }

        await db.SaveChangesAsync(cancellationToken);
        return duePosts.Count;
    }
}
