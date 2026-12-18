using Hawli.BuildingBlocks.Persistence;
using Hawli.PosterService.Domain;
using Microsoft.EntityFrameworkCore;

namespace Hawli.PosterService.Persistence;

public sealed class PosterDbContext : DbContext, IOutboxDbContext, IIdempotentDbContext
{
    public PosterDbContext(DbContextOptions<PosterDbContext> options) : base(options) { }

    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostMedia> PostMedia => Set<PostMedia>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<PostShare> PostShares => Set<PostShare>();
    public DbSet<CreatorUserReadModel> CreatorUsers => Set<CreatorUserReadModel>();
    public DbSet<CharityFollowerReadModel> CharityFollowers => Set<CharityFollowerReadModel>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyHawliOutboxMapping();
        modelBuilder.ApplyHawliIdempotencyMapping();

        modelBuilder.Entity<Post>(entity =>
        {
            entity.ToTable("posts");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.SubmissionId).HasColumnName("submission_id").IsRequired();
            entity.Property(x => x.CreatorId).HasColumnName("creator_id").IsRequired();
            entity.Property(x => x.Title).HasColumnName("title").HasMaxLength(200);
            entity.Property(x => x.Category).HasColumnName("category").HasMaxLength(100);
            entity.Property(x => x.Description).HasColumnName("description").IsRequired();
            entity.Property(x => x.GoalAmount).HasColumnName("goal_amount").HasColumnType("numeric(12,2)").IsRequired();
            entity.Property(x => x.RaisedAmount).HasColumnName("raised_amount").HasColumnType("numeric(12,2)").HasDefaultValue(0m);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.DonorCount).HasColumnName("donor_count").HasDefaultValue(0);
            entity.Property(x => x.ShareCount).HasColumnName("share_count").HasDefaultValue(0);
            entity.Property(x => x.Deadline).HasColumnName("deadline");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.PaypalLink).HasColumnName("paypal_link").HasMaxLength(500);
            entity.Property(x => x.BankIban).HasColumnName("bank_iban").HasMaxLength(64);
            entity.Property(x => x.BankDetails).HasColumnName("bank_details").HasMaxLength(500);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.SubmissionId).IsUnique().HasDatabaseName("ux_posts_submission_id");
            entity.HasIndex(x => new { x.Status, x.Category, x.CreatedAt }).HasDatabaseName("ix_posts_status_category_created_at");
            entity.HasIndex(x => x.CreatorId).HasDatabaseName("ix_posts_creator_id");
        });

        modelBuilder.Entity<PostMedia>(entity =>
        {
            entity.ToTable("post_media");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id").IsRequired();
            entity.Property(x => x.MediaType).HasColumnName("media_type").HasMaxLength(20).IsRequired();
            entity.Property(x => x.StorageKey).HasColumnName("storage_key").HasMaxLength(500).IsRequired();
            entity.Property(x => x.Url).HasColumnName("url").HasMaxLength(1000).IsRequired();
            entity.Property(x => x.SortOrder).HasColumnName("sort_order").HasDefaultValue(0);

            entity.HasIndex(x => x.PostId).HasDatabaseName("ix_post_media_post_id");

            entity.HasOne(x => x.Post)
                .WithMany(x => x.Media)
                .HasForeignKey(x => x.PostId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Read-only projection of User Service's 'users' table (excluded from Poster Service migrations).
        modelBuilder.Entity<CreatorUserReadModel>(entity =>
        {
            entity.ToTable("users", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.FullName).HasColumnName("full_name");
            entity.Property(x => x.UserType).HasColumnName("user_type");
            entity.Property(x => x.CharityStatus).HasColumnName("charity_status");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.PayoutStatus).HasColumnName("payout_status");
            entity.Property(x => x.PaypalLink).HasColumnName("paypal_link");
            entity.Property(x => x.BankIban).HasColumnName("bank_iban");
            entity.Property(x => x.BankDetails).HasColumnName("bank_details");
        });

        modelBuilder.Entity<CharityFollowerReadModel>(entity =>
        {
            entity.ToTable("charity_followers", t => t.ExcludeFromMigrations());
            entity.HasKey(x => new { x.FollowerUserId, x.CharityUserId });

            entity.Property(x => x.FollowerUserId).HasColumnName("follower_user_id");
            entity.Property(x => x.CharityUserId).HasColumnName("charity_user_id");
        });

        modelBuilder.Entity<Comment>(entity =>
        {
            entity.ToTable("comments");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id").IsRequired();
            entity.Property(x => x.AuthorId).HasColumnName("author_id");
            entity.Property(x => x.DonationId).HasColumnName("donation_id");
            entity.Property(x => x.GuestName).HasColumnName("guest_name").HasMaxLength(150);
            entity.Property(x => x.Content).HasColumnName("content").IsRequired();
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted").HasDefaultValue(false);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.PostId, x.CreatedAt }).HasDatabaseName("ix_comments_post_id_created_at");

            entity.HasOne(x => x.Post)
                .WithMany()
                .HasForeignKey(x => x.PostId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PostShare>(entity =>
        {
            entity.ToTable("post_shares");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id").IsRequired();
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.Channel).HasColumnName("channel").HasMaxLength(40).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.PostId).HasDatabaseName("ix_post_shares_post_id");
        });
    }
}
