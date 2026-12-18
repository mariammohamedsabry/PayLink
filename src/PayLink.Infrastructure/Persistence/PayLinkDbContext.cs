using Microsoft.EntityFrameworkCore;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallet;

namespace PayLink.Infrastructure.Persistence;

public class PayLinkDbContext : DbContext
{
    public PayLinkDbContext(DbContextOptions<PayLinkDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<JournalTransaction> JournalTransactions => Set<JournalTransaction>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<TopUp> TopUps => Set<TopUp>();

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
            entity.HasMany<LedgerEntry>("_entries").WithOne().HasForeignKey(x => x.JournalTransactionId).OnDelete(DeleteBehavior.Restrict);
            entity.Navigation("_entries").UsePropertyAccessMode(PropertyAccessMode.Field);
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
            entity.HasOne<Wallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>().WithMany().HasForeignKey(x => x.AgentUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
