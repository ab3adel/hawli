using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hawli.BuildingBlocks.Persistence;

/// <summary>
/// Idempotently creates each service's write-owned tables in the shared PostgreSQL database on startup.
/// </summary>
public static partial class SchemaInitializerExtensions
{
    public static async Task InitializeHawliSchemaAsync<TDbContext>(
        this WebApplication app,
        Func<TDbContext, IServiceProvider, Task>? seedAsync = null)
        where TDbContext : DbContext
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<TDbContext>>();

        if (!db.Database.IsRelational())
        {
            return;
        }

        const int maxAttempts = 10;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                var ddl = db.Database.GenerateCreateScript();
                var idempotentDdl = MakeIdempotent(ddl);
                await db.Database.ExecuteSqlRawAsync(idempotentDdl);

                if (seedAsync is not null)
                {
                    await seedAsync(db, scope.ServiceProvider);
                }

                logger.LogInformation("Initialized PostgreSQL schema for {DbContext}.", typeof(TDbContext).Name);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                logger.LogWarning(ex,
                    "Schema initialization attempt {Attempt}/{MaxAttempts} for {DbContext} failed; retrying in 2s...",
                    attempt, maxAttempts, typeof(TDbContext).Name);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    private static string MakeIdempotent(string ddl)
    {
        var result = CreateTableRegex().Replace(ddl, "CREATE TABLE IF NOT EXISTS ");
        result = CreateUniqueIndexRegex().Replace(result, "CREATE UNIQUE INDEX IF NOT EXISTS ");
        result = CreateIndexRegex().Replace(result, "CREATE INDEX IF NOT EXISTS ");
        return result;
    }

    [GeneratedRegex(@"CREATE TABLE\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableRegex();

    [GeneratedRegex(@"CREATE UNIQUE INDEX\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CreateUniqueIndexRegex();

    [GeneratedRegex(@"CREATE INDEX\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CreateIndexRegex();
}
