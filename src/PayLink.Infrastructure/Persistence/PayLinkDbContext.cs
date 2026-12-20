using Microsoft.EntityFrameworkCore;
using PayLink.Application.Abstractions;
using PayLink.Domain.Audit;
using PayLink.Domain.Messaging;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;
using PayLink.Domain.Billers;
using PayLink.Domain.Payments;
using PayLink.Domain.Notifications;
using PayLink.Domain.Reconciliation;
using PayLink.Domain.Settings;

namespace PayLink.Infrastructure.Persistence;

public class PayLinkDbContext : DbContext
{
    private readonly IAuditActor? _auditActor;

    // The actor is optional so design-time tools (dotnet ef) can still create the context with options only.
    public PayLinkDbContext(DbContextOptions<PayLinkDbContext> options, IAuditActor? auditActor = null) : base(options) =>
        _auditActor = auditActor;

    public DbSet<User> Users => Set<User>();
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<JournalTransaction> JournalTransactions => Set<JournalTransaction>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<TopUp> TopUps => Set<TopUp>();
    public DbSet<Biller> Billers => Set<Biller>();
    public DbSet<BillerServiceItem> BillerServices => Set<BillerServiceItem>();
    public DbSet<ServiceInputField> ServiceInputFields => Set<ServiceInputField>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentStatusChange> PaymentStatusChanges => Set<PaymentStatusChange>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<ReconciliationRun> ReconciliationRuns => Set<ReconciliationRun>();
    public DbSet<AuditRecord> AuditRecords => Set<AuditRecord>();
    public DbSet<SettingOverride> SettingOverrides => Set<SettingOverride>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    // FR-25 / NFR-05: every new journal transaction (every money movement) gets an audit record in the same save,
    // so a movement cannot be committed without its who, when and why.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AuditNewJournals();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AuditNewJournals();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AuditNewJournals()
    {
        var newJournals = ChangeTracker.Entries<JournalTransaction>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => entry.Entity)
            .ToList();

        foreach (var journal in newJournals)
            AuditRecords.Add(AuditRecord.ForJournal(journal, _auditActor?.Name ?? "system"));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(x => x.UserId);
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(x => x.FullName).HasColumnName("full_name").HasMaxLength(150).IsRequired();
            entity.Property(x => x.PhoneNumber).HasColumnName("phone_number").HasMaxLength(20).IsRequired();
            entity.HasIndex(x => x.PhoneNumber).IsUnique();
            entity.Property(x => x.Email).HasColumnName("email").HasMaxLength(150);
            entity.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(255).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        });

        modelBuilder.Entity<CustomerProfile>(entity =>
        {
            entity.ToTable("customer_profiles");
            entity.HasKey(x => x.UserId);
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.VerificationLevel).HasColumnName("verification_level").HasConversion<string>().HasMaxLength(10).IsRequired();
            entity.Property(x => x.Status).HasColumnName("account_status").HasConversion<string>().HasMaxLength(10).IsRequired();
            entity.Property(x => x.BlockedUntil).HasColumnName("blocked_until");
            entity.HasOne<User>().WithOne().HasForeignKey<CustomerProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Wallet>(entity =>
        {
            entity.ToTable("wallets");
            entity.HasKey(x => x.WalletId);
            entity.Property(x => x.WalletId).HasColumnName("wallet_id");
            entity.Property(x => x.OwnerUserId).HasColumnName("owner_user_id");
            entity.HasIndex(x => x.OwnerUserId).IsUnique();
            entity.Property(x => x.Currency).HasColumnName("currency").HasColumnType("char(3)").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.HasOne<User>().WithOne().HasForeignKey<Wallet>(x => x.OwnerUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JournalTransaction>(entity =>
        {
            entity.ToTable("journal_transactions");
            entity.HasKey(x => x.JournalTransactionId);
            entity.Property(x => x.JournalTransactionId).HasColumnName("journal_id");
            entity.Property(x => x.Type).HasColumnName("transaction_type").HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(255).IsRequired();
            entity.Property(x => x.PostedAt).HasColumnName("posted_at").IsRequired();
            entity.HasMany(x => x.Entries)
    .WithOne()
    .HasForeignKey(x => x.JournalTransactionId)
    .OnDelete(DeleteBehavior.Restrict);

            entity.Navigation(x => x.Entries)
                .HasField("_entries")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<LedgerEntry>(entity =>
        {
            entity.ToTable("ledger_entries");
            entity.HasKey(x => x.LedgerEntryId);
            entity.Property(x => x.LedgerEntryId).HasColumnName("entry_id");
            entity.Property(x => x.JournalTransactionId).HasColumnName("journal_id");
            entity.Property(x => x.WalletId).HasColumnName("wallet_id");
            entity.Property(x => x.AccountCategory).HasColumnName("account_category").HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(x => x.Direction).HasColumnName("direction")
                .HasConversion(value => value == LedgerDirection.Debit ? "D" : "C", value => value == "D" ? LedgerDirection.Debit : LedgerDirection.Credit)
                .HasColumnType("char(1)").IsRequired();
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 2).IsRequired();
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Hold>(entity =>
        {
            entity.ToTable("holds");
            entity.HasKey(x => x.HoldId);
            entity.Property(x => x.HoldId).HasColumnName("hold_id");
            entity.Property(x => x.WalletId).HasColumnName("wallet_id");
            entity.Property(x => x.PaymentId).HasColumnName("payment_id");
            entity.HasIndex(x => x.PaymentId).IsUnique();
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(15).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.ReleasedAt).HasColumnName("released_at");
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TopUp>(entity =>
        {
            entity.ToTable("top_ups");
            entity.HasKey(x => x.TopUpId);
            entity.Property(x => x.TopUpId).HasColumnName("top_up_id");
            entity.Property(x => x.WalletId).HasColumnName("wallet_id");
            entity.Property(x => x.AgentUserId).HasColumnName("agent_user_id");
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.Method).HasColumnName("method").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(15).IsRequired();
            entity.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();
            entity.Property(x => x.JournalTransactionId).HasColumnName("journal_id").IsRequired();
            entity.HasIndex(x => x.JournalTransactionId).IsUnique();
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AgentUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalTransaction>().WithOne().HasForeignKey<TopUp>(x => x.JournalTransactionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Biller>(entity =>
        {
            entity.ToTable("billers");
            entity.HasKey(x => x.BillerId);
            entity.Property(x => x.BillerId).HasColumnName("biller_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(500);
            entity.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        modelBuilder.Entity<BillerServiceItem>(entity =>
        {
            entity.ToTable("biller_services", table => table.HasCheckConstraint("CK_biller_services_amount_range", "[minimum_amount] >= 5 AND [maximum_amount] <= 10000 AND [minimum_amount] <= [maximum_amount]"));
            entity.HasKey(x => x.BillerServiceId);
            entity.Property(x => x.BillerServiceId).HasColumnName("biller_service_id");
            entity.Property(x => x.BillerId).HasColumnName("biller_id").IsRequired();
            entity.HasIndex(x => new { x.BillerId, x.Code }).IsUnique();
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(30).IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
            entity.Property(x => x.MinimumAmount).HasColumnName("minimum_amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.MaximumAmount).HasColumnName("maximum_amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.Currency).HasColumnName("currency").HasColumnType("char(3)").IsRequired();
            entity.Property(x => x.InquiryMode).HasColumnName("inquiry_mode").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasOne<Biller>().WithMany().HasForeignKey(x => x.BillerId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceInputField>(entity =>
        {
            entity.ToTable("service_input_fields", table => table.HasCheckConstraint("CK_service_input_fields_length", "([min_length] IS NULL OR [min_length] >= 0) AND ([max_length] IS NULL OR [max_length] > 0) AND ([min_length] IS NULL OR [max_length] IS NULL OR [min_length] <= [max_length])"));
            entity.HasKey(x => x.ServiceInputFieldId);
            entity.Property(x => x.ServiceInputFieldId).HasColumnName("service_input_field_id");
            entity.Property(x => x.BillerServiceId).HasColumnName("biller_service_id").IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(50).IsRequired();
            entity.HasIndex(x => new { x.BillerServiceId, x.Name }).IsUnique();
            entity.Property(x => x.Label).HasColumnName("label").HasMaxLength(100).IsRequired();
            entity.Property(x => x.FieldType).HasColumnName("field_type").HasConversion<string>().HasMaxLength(10).IsRequired();
            entity.Property(x => x.IsRequired).HasColumnName("is_required").IsRequired();
            entity.Property(x => x.DisplayOrder).HasColumnName("display_order").IsRequired();
            entity.Property(x => x.MinLength).HasColumnName("min_length");
            entity.Property(x => x.MaxLength).HasColumnName("max_length");
            entity.Property(x => x.ValidationPattern).HasColumnName("validation_pattern").HasMaxLength(250);
            entity.Property(x => x.IsActive).HasColumnName("is_active").IsRequired();
            entity.HasOne<BillerServiceItem>().WithMany().HasForeignKey(x => x.BillerServiceId).OnDelete(DeleteBehavior.Restrict);
        });


        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments", table =>
            {
                table.HasCheckConstraint("CK_payments_amounts", "[bill_amount] > 0 AND [fee_amount] >= 0");
            });
            entity.HasKey(x => x.PaymentId);
            entity.Property(x => x.PaymentId).HasColumnName("payment_id");
            entity.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(30).IsRequired();
            entity.HasIndex(x => x.Reference).IsUnique();
            entity.Property(x => x.CustomerUserId).HasColumnName("customer_user_id").IsRequired();
            entity.Property(x => x.WalletId).HasColumnName("wallet_id").IsRequired();
            entity.Property(x => x.AgentUserId).HasColumnName("agent_user_id");
            entity.Property(x => x.BillerCode).HasColumnName("biller_code").HasMaxLength(30).IsRequired();
            entity.Property(x => x.ServiceCode).HasColumnName("service_code").HasMaxLength(30).IsRequired();
            entity.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(100).IsRequired();
            // Idempotency (hard case 1): the database itself refuses a second payment with the same key for one customer.
            entity.HasIndex(x => new { x.CustomerUserId, x.IdempotencyKey }).IsUnique();
            entity.Property(x => x.BillAmount).HasColumnName("bill_amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.FeeAmount).HasColumnName("fee_amount").HasPrecision(18, 2).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.HasIndex(x => x.Status);
            entity.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(255);
            entity.Property(x => x.StatusChecks).HasColumnName("status_checks").IsRequired();
            entity.Property(x => x.NextStatusCheckAt).HasColumnName("next_status_check_at");
            entity.HasIndex(x => new { x.Status, x.NextStatusCheckAt });
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AgentUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.History)
                .WithOne()
                .HasForeignKey(x => x.PaymentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(x => x.History)
                .HasField("_history")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<PaymentStatusChange>(entity =>
        {
            entity.ToTable("payment_status_changes");
            entity.HasKey(x => x.PaymentStatusChangeId);
            entity.Property(x => x.PaymentStatusChangeId).HasColumnName("status_change_id");
            entity.Property(x => x.PaymentId).HasColumnName("payment_id").IsRequired();
            entity.HasIndex(x => x.PaymentId);
            entity.Property(x => x.From).HasColumnName("from_status").HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.To).HasColumnName("to_status").HasConversion<string>().HasMaxLength(20).IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(255);
            entity.Property(x => x.ChangedAt).HasColumnName("changed_at").IsRequired();
        });

        modelBuilder.Entity<AuditRecord>(entity =>
        {
            entity.ToTable("audit_records");
            entity.HasKey(x => x.AuditRecordId);
            entity.Property(x => x.AuditRecordId).HasColumnName("audit_record_id");
            entity.Property(x => x.Actor).HasColumnName("actor").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Action).HasColumnName("action").HasMaxLength(60).IsRequired();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
            entity.Property(x => x.ReferenceType).HasColumnName("reference_type").HasMaxLength(40);
            entity.Property(x => x.ReferenceId).HasColumnName("reference_id").HasMaxLength(60);
            entity.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();
            entity.Property<long?>("JournalTransactionId").HasColumnName("journal_transaction_id");
            entity.HasOne(x => x.Journal).WithMany().HasForeignKey("JournalTransactionId").OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex("JournalTransactionId");
            entity.HasIndex(x => new { x.ReferenceType, x.ReferenceId });
            entity.HasIndex(x => x.OccurredAt);
        });

        // FR-24: fee and limit values changed by an administrator; a key without a row keeps its value from appsettings.json.
        modelBuilder.Entity<SettingOverride>(entity =>
        {
            entity.ToTable("settings");
            entity.HasKey(x => x.Key);
            entity.Property(x => x.Key).HasColumnName("setting_key").HasMaxLength(100);
            entity.Property(x => x.Value).HasColumnName("setting_value").HasMaxLength(100).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        });

        modelBuilder.Entity<ReconciliationRun>(entity =>
        {
            entity.ToTable("reconciliation_runs");
            entity.HasKey(x => x.RunId);
            entity.Property(x => x.RunId).HasColumnName("run_id");
            entity.Property(x => x.BillerCode).HasColumnName("biller_code").HasMaxLength(30).IsRequired();
            entity.Property(x => x.ReportDate).HasColumnName("report_date").HasColumnType("date").IsRequired();
            entity.Property(x => x.RunAt).HasColumnName("run_at").IsRequired();
            entity.Property(x => x.CheckedCount).HasColumnName("checked_count").IsRequired();
            entity.HasIndex(x => new { x.BillerCode, x.ReportDate });
            entity.HasMany(x => x.Differences)
                .WithOne()
                .HasForeignKey(x => x.RunId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(x => x.Differences)
                .HasField("_differences")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<ReconciliationDifference>(entity =>
        {
            entity.ToTable("reconciliation_differences");
            entity.HasKey(x => x.DifferenceId);
            entity.Property(x => x.DifferenceId).HasColumnName("difference_id");
            entity.Property(x => x.RunId).HasColumnName("run_id").IsRequired();
            entity.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(40).IsRequired();
            entity.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(30).IsRequired();
            entity.HasIndex(x => x.Reference);
            entity.Property(x => x.LocalStatus).HasColumnName("local_status").HasMaxLength(20);
            entity.Property(x => x.LocalAmount).HasColumnName("local_amount").HasPrecision(18, 2);
            entity.Property(x => x.BillerAmount).HasColumnName("biller_amount").HasPrecision(18, 2);
            entity.Property(x => x.Action).HasColumnName("action").HasConversion<string>().HasMaxLength(30).IsRequired();
            entity.Property(x => x.Note).HasColumnName("note").HasMaxLength(255).IsRequired();
            entity.Property(x => x.ReviewStatus).HasColumnName("review_status").HasConversion<string>().HasMaxLength(10).IsRequired();
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(x => x.NotificationId);
            entity.Property(x => x.NotificationId).HasColumnName("notification_id");
            entity.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            entity.HasIndex(x => x.UserId);
            entity.Property(x => x.PaymentReference).HasColumnName("payment_reference").HasMaxLength(30);
            entity.Property(x => x.Channel).HasColumnName("channel").HasConversion<string>().HasMaxLength(10).IsRequired();
            entity.Property(x => x.Message).HasColumnName("message").HasMaxLength(500).IsRequired();
            entity.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(15).IsRequired();
            entity.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
            entity.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
            entity.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(255);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        // Events waiting to be sent to the message broker (outbox pattern).
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(x => x.OutboxMessageId);
            entity.Property(x => x.OutboxMessageId).HasColumnName("outbox_message_id");
            entity.Property(x => x.RoutingKey).HasColumnName("routing_key").HasMaxLength(100).IsRequired();
            entity.Property(x => x.Payload).HasColumnName("payload").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(x => x.PublishedAt).HasColumnName("published_at");
            entity.HasIndex(x => x.PublishedAt);
            entity.Property(x => x.Attempts).HasColumnName("attempts").IsRequired();
            entity.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(255);
        });

        // A hold belongs to exactly one payment (the unique index on holds.payment_id already exists).
        modelBuilder.Entity<Hold>()
            .HasOne<Payment>()
            .WithOne()
            .HasForeignKey<Hold>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Initial catalogue records required by the project brief. Provider connectivity is added in Biller Integration.
        var catalogueSeedTime = new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);
        modelBuilder.Entity<Biller>().HasData(
            new { BillerId = 1L, Code = "ELECTROCO", Name = "ElectroCo", Description = "Electricity bills", IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null },
            new { BillerId = 2L, Code = "AQUACO", Name = "AquaCo", Description = "Water bills", IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null },
            new { BillerId = 3L, Code = "TOPUPNET", Name = "TopUpNet", Description = "Mobile top-up", IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null });

        modelBuilder.Entity<BillerServiceItem>().HasData(
            new { BillerServiceId = 1L, BillerId = 1L, Code = "ELECTRICITY", Name = "Electricity", MinimumAmount = 5m, MaximumAmount = 10000m, Currency = "EGP", InquiryMode = InquiryMode.Live, IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null },
            new { BillerServiceId = 2L, BillerId = 2L, Code = "WATER", Name = "Water", MinimumAmount = 5m, MaximumAmount = 10000m, Currency = "EGP", InquiryMode = InquiryMode.Live, IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null },
            new { BillerServiceId = 3L, BillerId = 3L, Code = "MOBILE_TOPUP", Name = "Mobile Top-up", MinimumAmount = 5m, MaximumAmount = 10000m, Currency = "EGP", InquiryMode = InquiryMode.LocalQuote, IsActive = true, CreatedAt = catalogueSeedTime, UpdatedAt = (DateTime?)null });

        modelBuilder.Entity<ServiceInputField>().HasData(
            new { ServiceInputFieldId = 1L, BillerServiceId = 1L, Name = "meter_number", Label = "Meter Number", FieldType = InputFieldType.Text, IsRequired = true, DisplayOrder = 1, MinLength = (int?)6, MaxLength = (int?)20, ValidationPattern = (string?)null, IsActive = true },
            new { ServiceInputFieldId = 2L, BillerServiceId = 2L, Name = "account_number", Label = "Water Account Number", FieldType = InputFieldType.Text, IsRequired = true, DisplayOrder = 1, MinLength = (int?)6, MaxLength = (int?)20, ValidationPattern = (string?)null, IsActive = true },
            new { ServiceInputFieldId = 3L, BillerServiceId = 3L, Name = "phone_number", Label = "Mobile Number", FieldType = InputFieldType.Text, IsRequired = true, DisplayOrder = 1, MinLength = (int?)11, MaxLength = (int?)15, ValidationPattern = (string?)null, IsActive = true });

    }
}
