using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Infrastructure.Persistence;

public class FinLedgerDbContext : DbContext, IFinLedgerDbContext
{
    public FinLedgerDbContext(DbContextOptions<FinLedgerDbContext> options) : base(options) { }

    public DbSet<Department> Departments => Set<Department>();
    public DbSet<User> Users => Set<User>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ChartOfAccount> ChartOfAccounts => Set<ChartOfAccount>();
    public DbSet<TaxCode> TaxCodes => Set<TaxCode>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<SalesDeal> SalesDeals => Set<SalesDeal>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<BillLine> BillLines => Set<BillLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ExpenseClaim> ExpenseClaims => Set<ExpenseClaim>();
    public DbSet<ExpenseLine> ExpenseLines => Set<ExpenseLine>();
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<AlertRule> AlertRules => Set<AlertRule>();
    public DbSet<SystemAlert> SystemAlerts => Set<SystemAlert>();
    public DbSet<SystemModule> SystemModules => Set<SystemModule>();
    public DbSet<ModuleFeature> ModuleFeatures => Set<ModuleFeature>();
    public DbSet<ModuleTable> ModuleTables => Set<ModuleTable>();
    public DbSet<ModuleTableColumn> ModuleTableColumns => Set<ModuleTableColumn>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Department>(e =>
        {
            e.ToTable("DEPARTMENTS").HasKey(x => x.DepartmentID);
            e.HasIndex(x => x.DepartmentCode).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
        });

        mb.Entity<User>(e =>
        {
            e.ToTable("USERS").HasKey(x => x.UserID);
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.Role).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<FiscalPeriod>(e =>
        {
            e.ToTable("FISCAL_PERIODS").HasKey(x => x.PeriodID);
            e.HasIndex(x => x.PeriodName).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
        });

        mb.Entity<AuditLog>(e =>
        {
            e.ToTable("AUDIT_LOGS").HasKey(x => x.LogID);
            e.Property(x => x.ActionType).HasConversion<string>();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<ChartOfAccount>(e =>
        {
            e.ToTable("CHART_OF_ACCOUNTS").HasKey(x => x.AccountID);
            e.HasIndex(x => x.AccountCode).IsUnique();
            e.Property(x => x.AccountType).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.HasOne(x => x.ParentAccount).WithMany().HasForeignKey(x => x.ParentAccountID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<TaxCode>(e =>
        {
            e.ToTable("TAX_CODES").HasKey(x => x.TaxID);
            e.Property(x => x.Code).HasColumnName("TaxCode");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.TaxType).HasConversion<string>();
            e.Property(x => x.Rate).HasPrecision(5, 2);
            e.Property(x => x.Status).HasConversion<string>();
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<JournalEntry>(e =>
        {
            e.ToTable("JOURNAL_ENTRIES").HasKey(x => x.JournalEntryID);
            e.HasIndex(x => x.EntryNumber).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.ReversesEntry).WithMany().HasForeignKey(x => x.ReversesEntryID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<JournalLine>(e =>
        {
            e.ToTable("JOURNAL_LINES").HasKey(x => x.JournalLineID);
            e.Property(x => x.Debit).HasPrecision(18, 2);
            e.Property(x => x.Credit).HasPrecision(18, 2);
            e.HasOne(x => x.JournalEntry).WithMany(j => j.Lines).HasForeignKey(x => x.JournalEntryID).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Customer>(e =>
        {
            e.ToTable("CUSTOMERS").HasKey(x => x.CustomerID);
            e.HasIndex(x => x.CustomerCode).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
        });

        mb.Entity<SalesDeal>(e =>
        {
            e.ToTable("SALES_DEALS").HasKey(x => x.DealID);
            e.HasIndex(x => x.DealNumber).IsUnique();
            e.Property(x => x.Stage).HasConversion<string>();
            e.Property(x => x.ExpectedAmount).HasPrecision(18, 2);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ConvertedInvoice).WithMany().HasForeignKey(x => x.ConvertedInvoiceID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Invoice>(e =>
        {
            e.ToTable("INVOICES").HasKey(x => x.InvoiceID);
            e.HasIndex(x => x.InvoiceNumber).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<InvoiceLine>(e =>
        {
            e.ToTable("INVOICE_LINES").HasKey(x => x.InvoiceLineID);
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.HasOne(x => x.Invoice).WithMany(i => i.Lines).HasForeignKey(x => x.InvoiceID).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TaxCode).WithMany().HasForeignKey(x => x.TaxID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Vendor>(e =>
        {
            e.ToTable("VENDORS").HasKey(x => x.VendorID);
            e.HasIndex(x => x.VendorCode).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
        });

        mb.Entity<Bill>(e =>
        {
            e.ToTable("BILLS").HasKey(x => x.BillID);
            e.HasIndex(x => new { x.VendorID, x.BillNumber }).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Vendor).WithMany().HasForeignKey(x => x.VendorID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.WithholdingTax).WithMany().HasForeignKey(x => x.WithholdingTaxID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<BillLine>(e =>
        {
            e.ToTable("BILL_LINES").HasKey(x => x.BillLineID);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasOne(x => x.Bill).WithMany(b => b.Lines).HasForeignKey(x => x.BillID).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TaxCode).WithMany().HasForeignKey(x => x.TaxID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Payment>(e =>
        {
            e.ToTable("PAYMENTS").HasKey(x => x.PaymentID);
            e.HasIndex(x => x.PaymentNumber).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Invoice).WithMany(i => i.Payments).HasForeignKey(x => x.InvoiceID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Bill).WithMany(b => b.Payments).HasForeignKey(x => x.BillID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<ExpenseClaim>(e =>
        {
            e.ToTable("EXPENSE_CLAIMS").HasKey(x => x.ClaimID);
            e.HasIndex(x => x.ClaimNumber).IsUnique();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JournalEntry).WithMany().HasForeignKey(x => x.JournalEntryID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<ExpenseLine>(e =>
        {
            e.ToTable("EXPENSE_LINES").HasKey(x => x.ExpenseLineID);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasOne(x => x.Claim).WithMany(c => c.Lines).HasForeignKey(x => x.ClaimID).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Budget>(e =>
        {
            e.ToTable("BUDGETS").HasKey(x => x.BudgetID);
            e.HasIndex(x => new { x.PeriodID, x.AccountID, x.DepartmentID }).IsUnique();
            e.Property(x => x.BudgetAmount).HasPrecision(18, 2);
            e.HasOne(x => x.Period).WithMany().HasForeignKey(x => x.PeriodID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<AlertRule>(e =>
        {
            e.ToTable("ALERT_RULES").HasKey(x => x.RuleID);
            e.HasIndex(x => x.RuleCode).IsUnique();
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
            e.Property(x => x.Severity).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.RuleKind).HasConversion<string>();
        });

        mb.Entity<SystemAlert>(e =>
        {
            e.ToTable("SYSTEM_ALERTS").HasKey(x => x.AlertID);
            e.HasOne(x => x.Rule).WithMany().HasForeignKey(x => x.RuleID).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserID).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<SystemModule>(e =>
        {
            e.ToTable("SYSTEM_MODULES").HasKey(x => x.ModuleID);
            e.HasIndex(x => x.ModuleCode).IsUnique();
            e.HasIndex(x => x.DisplayName).IsUnique();
            e.Property(x => x.ModuleCode).HasMaxLength(64);
            e.Property(x => x.Icon).HasMaxLength(40);
            e.Property(x => x.Version).HasMaxLength(24);
            e.Property(x => x.AllowedRoles).HasMaxLength(256);
            e.Property(x => x.UpdatedBy).HasMaxLength(128);
        });

        mb.Entity<ModuleFeature>(e =>
        {
            e.ToTable("MODULE_FEATURES").HasKey(x => x.FeatureID);
            e.HasIndex(x => new { x.ModuleID, x.Title }).IsUnique();
            e.Property(x => x.Route).HasMaxLength(128);
            e.Property(x => x.ExternalUrl).HasMaxLength(512);
            e.Property(x => x.Owner).HasMaxLength(128);
            e.HasOne(x => x.Module).WithMany(m => m.Features)
                .HasForeignKey(x => x.ModuleID).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<ModuleTable>(e =>
        {
            e.ToTable("MODULE_TABLES").HasKey(x => x.ModuleTableID);
            e.HasIndex(x => x.TableName).IsUnique();
            e.Property(x => x.TableName).HasMaxLength(64);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(512);
            e.Property(x => x.CreatedBy).HasMaxLength(128);
            e.HasOne(x => x.Module).WithMany()
                .HasForeignKey(x => x.ModuleID).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<ModuleTableColumn>(e =>
        {
            e.ToTable("MODULE_TABLE_COLUMNS").HasKey(x => x.ModuleTableColumnID);
            e.HasIndex(x => new { x.ModuleTableID, x.ColumnName }).IsUnique();
            e.Property(x => x.ColumnName).HasMaxLength(64);
            e.Property(x => x.DataType).HasConversion<string>();
            e.Property(x => x.ReferenceTable).HasMaxLength(64);
            e.Property(x => x.ReferenceColumn).HasMaxLength(64);
            e.HasOne(x => x.Table).WithMany(t => t.Columns)
                .HasForeignKey(x => x.ModuleTableID).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>
    /// Enforces BIR CAS immutability at the persistence boundary: a posted
    /// financial document can never be edited or deleted in place, and the
    /// audit trail can only be appended to. Corrections must go through a
    /// reversing entry (status transitions to Reversed are allowed).
    /// </summary>
    public const string PostedDocumentImmutableMessage =
        FinLedger.Application.Services.BirCompliance.PostedDocumentImmutableMessage;

    public override int SaveChanges()
    {
        EnforceImmutability();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        EnforceImmutability();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void EnforceImmutability()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity)
            {
                case AuditLog when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw DomainException.RuleViolation(
                        "AUDIT_LOGS is strictly append-only; audit records cannot be modified or deleted.");

                case JournalEntry when entry.State is EntityState.Modified or EntityState.Deleted:
                    if (WasPosted(entry, nameof(JournalEntry.Status)))
                        throw DomainException.RuleViolation(PostedDocumentImmutableMessage);
                    break;

                case Invoice when entry.State == EntityState.Deleted:
                    if (WasPosted(entry, nameof(Invoice.Status)))
                        throw DomainException.RuleViolation(PostedDocumentImmutableMessage);
                    break;

                case Invoice when entry.State == EntityState.Modified:
                    if (WasPosted(entry, nameof(Invoice.Status)) &&
                        !IsApprovedReversal(entry, nameof(Invoice.Status)))
                        throw DomainException.RuleViolation(PostedDocumentImmutableMessage);
                    break;

                case Bill when entry.State == EntityState.Deleted:
                    if (WasPosted(entry, nameof(Bill.Status)))
                        throw DomainException.RuleViolation(PostedDocumentImmutableMessage);
                    break;

                case Bill when entry.State == EntityState.Modified:
                    if (WasPosted(entry, nameof(Bill.Status)) &&
                        !IsApprovedReversal(entry, nameof(Bill.Status)))
                        throw DomainException.RuleViolation(PostedDocumentImmutableMessage);
                    break;
            }
        }
    }

    private static bool WasPosted(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, string statusProperty)
    {
        var property = entry.Properties.FirstOrDefault(p => p.Metadata.Name == statusProperty);
        return string.Equals(property?.OriginalValue?.ToString(), nameof(DocumentStatus.Posted), StringComparison.Ordinal);
    }

    private static bool IsApprovedReversal(
        Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, string statusProperty)
    {
        var status = entry.Properties.FirstOrDefault(p => p.Metadata.Name == statusProperty);
        if (!string.Equals(status?.CurrentValue?.ToString(), nameof(DocumentStatus.Reversed), StringComparison.Ordinal))
            return false;

        return entry.Properties
            .Where(p => p.IsModified)
            .All(p => p.Metadata.Name is "Status" or "Version");
    }
}
