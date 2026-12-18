using Hawli.AdminService.Domain;
using Hawli.BuildingBlocks.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Hawli.AdminService.Persistence;

public sealed class AdminDbContext : DbContext, IOutboxDbContext
{
    public AdminDbContext(DbContextOptions<AdminDbContext> options) : base(options) { }

    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Issue> Issues => Set<Issue>();
    public DbSet<AdminAuditLog> AuditLogs => Set<AdminAuditLog>();
    public DbSet<AdminUserReadModel> Users => Set<AdminUserReadModel>();
    public DbSet<AdminCharityDocumentReadModel> CharityDocuments => Set<AdminCharityDocumentReadModel>();
    public DbSet<AdminPostReadModel> Posts => Set<AdminPostReadModel>();
    public DbSet<AdminCommentReadModel> Comments => Set<AdminCommentReadModel>();
    public DbSet<AdminDonationReadModel> Donations => Set<AdminDonationReadModel>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyHawliOutboxMapping();

        modelBuilder.Entity<Report>(entity =>
        {
            entity.ToTable("reports");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ReporterId).HasColumnName("reporter_id").IsRequired();
            entity.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(30).IsRequired();
            entity.Property(x => x.TargetId).HasColumnName("target_id").IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Details).HasColumnName("details");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.ResolvedByAdminId).HasColumnName("resolved_by_admin_id");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.Status, x.CreatedAt }).HasDatabaseName("ix_reports_status_created_at");
            entity.HasIndex(x => new { x.TargetType, x.TargetId }).HasDatabaseName("ix_reports_target");
        });

        modelBuilder.Entity<Issue>(entity =>
        {
            entity.ToTable("issues");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.ReporterId).HasColumnName("reporter_id").IsRequired();
            entity.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(200).IsRequired();
            entity.Property(x => x.Description).HasColumnName("description").IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.AdminNotes).HasColumnName("admin_notes");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.Status, x.CreatedAt }).HasDatabaseName("ix_issues_status_created_at");
        });

        modelBuilder.Entity<AdminAuditLog>(entity =>
        {
            entity.ToTable("admin_audit_logs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.AdminId).HasColumnName("admin_id").IsRequired();
            entity.Property(x => x.Action).HasColumnName("action").HasMaxLength(50).IsRequired();
            entity.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(50).IsRequired();
            entity.Property(x => x.TargetId).HasColumnName("target_id").IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        });

        modelBuilder.Entity<AdminUserReadModel>(entity =>
        {
            entity.ToTable("users", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.Email).HasColumnName("email");
            entity.Property(x => x.FullName).HasColumnName("full_name");
            entity.Property(x => x.UserType).HasColumnName("user_type");
            entity.Property(x => x.CharityStatus).HasColumnName("charity_status");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<AdminCharityDocumentReadModel>(entity =>
        {
            entity.ToTable("charity_documents", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CharityUserId).HasColumnName("charity_user_id");
            entity.Property(x => x.DocumentType).HasColumnName("document_type");
            entity.Property(x => x.StorageKey).HasColumnName("storage_key");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.RejectionReason).HasColumnName("rejection_reason");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<AdminPostReadModel>(entity =>
        {
            entity.ToTable("posts", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CreatorId).HasColumnName("creator_id");
            entity.Property(x => x.Title).HasColumnName("title");
            entity.Property(x => x.Category).HasColumnName("category");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<AdminCommentReadModel>(entity =>
        {
            entity.ToTable("comments", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id");
            entity.Property(x => x.AuthorId).HasColumnName("author_id");
            entity.Property(x => x.IsDeleted).HasColumnName("is_deleted");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });

        modelBuilder.Entity<AdminDonationReadModel>(entity =>
        {
            entity.ToTable("donations", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id");
            entity.Property(x => x.DonorUserId).HasColumnName("donor_user_id");
            entity.Property(x => x.Amount).HasColumnName("amount");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
    }
}
