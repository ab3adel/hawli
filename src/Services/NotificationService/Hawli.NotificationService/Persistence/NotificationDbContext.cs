using Hawli.BuildingBlocks.Persistence;
using Hawli.NotificationService.Domain;
using Microsoft.EntityFrameworkCore;

namespace Hawli.NotificationService.Persistence;

public sealed class NotificationDbContext : DbContext, IIdempotentDbContext
{
    public NotificationDbContext(DbContextOptions<NotificationDbContext> options) : base(options) { }

    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<CharityFollowerReadModel> CharityFollowers => Set<CharityFollowerReadModel>();
    public DbSet<NotificationUserReadModel> Users => Set<NotificationUserReadModel>();
    public DbSet<NotificationPostReadModel> Posts => Set<NotificationPostReadModel>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyHawliIdempotencyMapping();

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.Type).HasColumnName("type").HasMaxLength(80).IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Body).HasColumnName("body").IsRequired();
            entity.Property(x => x.IsRead).HasColumnName("is_read").HasDefaultValue(false);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt }).HasDatabaseName("ix_notifications_user_read_created");
        });

        modelBuilder.Entity<CharityFollowerReadModel>(entity =>
        {
            entity.ToTable("charity_followers", t => t.ExcludeFromMigrations());
            entity.HasKey(x => new { x.FollowerUserId, x.CharityUserId });
            entity.Property(x => x.FollowerUserId).HasColumnName("follower_user_id");
            entity.Property(x => x.CharityUserId).HasColumnName("charity_user_id");
        });

        modelBuilder.Entity<NotificationUserReadModel>(entity =>
        {
            entity.ToTable("users", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Email).HasColumnName("email");
            entity.Property(x => x.FullName).HasColumnName("full_name");
        });

        modelBuilder.Entity<NotificationPostReadModel>(entity =>
        {
            entity.ToTable("posts", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CreatorId).HasColumnName("creator_id");
            entity.Property(x => x.Title).HasColumnName("title");
        });
    }
}
