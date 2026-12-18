using Hawli.BuildingBlocks.Persistence;
using Hawli.DonatorService.Domain;
using Microsoft.EntityFrameworkCore;

namespace Hawli.DonatorService.Persistence;

public sealed class DonatorDbContext : DbContext, IOutboxDbContext, IIdempotentDbContext
{
    public DonatorDbContext(DbContextOptions<DonatorDbContext> options) : base(options) { }

    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<PaymentWebhookEvent> PaymentWebhookEvents => Set<PaymentWebhookEvent>();
    public DbSet<DonatorPostReadModel> Posts => Set<DonatorPostReadModel>();
    public DbSet<DonatorUserReadModel> Users => Set<DonatorUserReadModel>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyHawliOutboxMapping();
        modelBuilder.ApplyHawliIdempotencyMapping();

        modelBuilder.Entity<Donation>(entity =>
        {
            entity.ToTable("donations");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.PostId).HasColumnName("post_id").IsRequired();
            entity.Property(x => x.DonorUserId).HasColumnName("donor_user_id");
            entity.Property(x => x.GuestName).HasColumnName("guest_name").HasMaxLength(150);
            entity.Property(x => x.GuestEmail).HasColumnName("guest_email").HasMaxLength(256);
            entity.Property(x => x.Amount).HasColumnName("amount").HasColumnType("numeric(12,2)").IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
            entity.Property(x => x.IsAnonymous).HasColumnName("is_anonymous").HasDefaultValue(false);
            entity.Property(x => x.SupporterComment).HasColumnName("supporter_comment");
            entity.Property(x => x.GatewayPaymentId).HasColumnName("gateway_payment_id").HasMaxLength(150).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => x.GatewayPaymentId).IsUnique().HasDatabaseName("ux_donations_gateway_payment_id");
            entity.HasIndex(x => new { x.PostId, x.Status }).HasDatabaseName("ix_donations_post_id_status");
            entity.HasIndex(x => x.DonorUserId).HasDatabaseName("ix_donations_donor_user_id");
        });

        modelBuilder.Entity<DonatorPostReadModel>(entity =>
        {
            entity.ToTable("posts", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.CreatorId).HasColumnName("creator_id");
            entity.Property(x => x.Title).HasColumnName("title");
            entity.Property(x => x.Currency).HasColumnName("currency");
            entity.Property(x => x.Deadline).HasColumnName("deadline");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.PaypalLink).HasColumnName("paypal_link");
            entity.Property(x => x.BankIban).HasColumnName("bank_iban");
        });

        modelBuilder.Entity<DonatorUserReadModel>(entity =>
        {
            entity.ToTable("users", t => t.ExcludeFromMigrations());
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.FullName).HasColumnName("full_name");
            entity.Property(x => x.Status).HasColumnName("status");
            entity.Property(x => x.PayoutAccountId).HasColumnName("payout_account_id");
            entity.Property(x => x.PayoutStatus).HasColumnName("payout_status");
        });

        modelBuilder.Entity<PaymentWebhookEvent>(entity =>
        {
            entity.ToTable("payment_webhook_events");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.GatewayEventId).HasColumnName("gateway_event_id").HasMaxLength(150).IsRequired();
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.ProcessedAt).HasColumnName("processed_at").IsRequired();

            entity.HasIndex(x => x.GatewayEventId).IsUnique().HasDatabaseName("ux_payment_webhook_events_gateway_event_id");
        });
    }
}
