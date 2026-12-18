using Hawli.BuildingBlocks.Persistence;
using Hawli.UserService.Domain;
using Microsoft.EntityFrameworkCore;

namespace Hawli.UserService.Persistence;

public sealed class UserDbContext : DbContext, IIdempotentDbContext
{
    public UserDbContext(DbContextOptions<UserDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<UserRefreshToken> RefreshTokens => Set<UserRefreshToken>();
    public DbSet<UserSocialLink> SocialLinks => Set<UserSocialLink>();
    public DbSet<CharityDocument> CharityDocuments => Set<CharityDocument>();
    public DbSet<CharityFollower> CharityFollowers => Set<CharityFollower>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyHawliIdempotencyMapping();

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Email).HasColumnName("email").HasMaxLength(256).IsRequired();
            entity.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(256).IsRequired();
            entity.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Bio).HasColumnName("bio");
            entity.Property(x => x.ContactPhone).HasColumnName("contact_phone").HasMaxLength(50);
            entity.Property(x => x.ContactEmail).HasColumnName("contact_email").HasMaxLength(256);
            entity.Property(x => x.StudyInfo).HasColumnName("study_info").HasMaxLength(300);
            entity.Property(x => x.Role).HasColumnName("role").HasMaxLength(30).IsRequired();
            entity.Property(x => x.UserType).HasColumnName("user_type").HasMaxLength(30).IsRequired();
            entity.Property(x => x.CharityStatus).HasColumnName("charity_status").HasMaxLength(30);
            entity.Property(x => x.FollowerCount).HasColumnName("follower_count").HasDefaultValue(0);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.PayoutAccountId).HasColumnName("payout_account_id").HasMaxLength(150);
            entity.Property(x => x.PayoutStatus).HasColumnName("payout_status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.PaypalLink).HasColumnName("paypal_link").HasMaxLength(500);
            entity.Property(x => x.BankIban).HasColumnName("bank_iban").HasMaxLength(64);
            entity.Property(x => x.BankDetails).HasColumnName("bank_details").HasMaxLength(500);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.Email).IsUnique().HasDatabaseName("ux_users_email");
            entity.HasIndex(x => new { x.UserType, x.CharityStatus }).HasDatabaseName("ix_users_type_charity_status");
        });

        modelBuilder.Entity<UserRefreshToken>(entity =>
        {
            entity.ToTable("user_refresh_tokens");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at").IsRequired();
            entity.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.ReplacedByTokenId).HasColumnName("replaced_by_token_id");

            entity.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_user_refresh_tokens_token_hash");
            entity.HasIndex(x => x.UserId).HasDatabaseName("ix_user_refresh_tokens_user_id");

            entity.HasOne(x => x.User)
                .WithMany(x => x.RefreshTokens)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserSocialLink>(entity =>
        {
            entity.ToTable("user_social_links");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(x => x.Platform).HasColumnName("platform").HasMaxLength(30).IsRequired();
            entity.Property(x => x.Url).HasColumnName("url").HasMaxLength(500).IsRequired();

            entity.HasIndex(x => x.UserId).HasDatabaseName("ix_user_social_links_user_id");

            entity.HasOne(x => x.User)
                .WithMany(x => x.SocialLinks)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CharityDocument>(entity =>
        {
            entity.ToTable("charity_documents");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CharityUserId).HasColumnName("charity_user_id").IsRequired();
            entity.Property(x => x.DocumentType).HasColumnName("document_type").HasMaxLength(40).IsRequired();
            entity.Property(x => x.StorageKey).HasColumnName("storage_key").HasMaxLength(500).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.RejectionReason).HasColumnName("rejection_reason");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.CharityUserId).HasDatabaseName("ix_charity_documents_charity_user_id");

            entity.HasOne(x => x.CharityUser)
                .WithMany(x => x.CharityDocuments)
                .HasForeignKey(x => x.CharityUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CharityFollower>(entity =>
        {
            entity.ToTable("charity_followers");
            entity.HasKey(x => new { x.FollowerUserId, x.CharityUserId });

            entity.Property(x => x.FollowerUserId).HasColumnName("follower_user_id");
            entity.Property(x => x.CharityUserId).HasColumnName("charity_user_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.CharityUserId).HasDatabaseName("ix_charity_followers_charity_user_id");
        });
    }
}
