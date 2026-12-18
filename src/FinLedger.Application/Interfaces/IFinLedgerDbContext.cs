using FinLedger.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FinLedger.Application.Interfaces;

public interface IFinLedgerDbContext
{
    DbSet<Department> Departments { get; }
    DbSet<User> Users { get; }
    DbSet<FiscalPeriod> FiscalPeriods { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<ChartOfAccount> ChartOfAccounts { get; }
    DbSet<TaxCode> TaxCodes { get; }
    DbSet<JournalEntry> JournalEntries { get; }
    DbSet<JournalLine> JournalLines { get; }
    DbSet<Customer> Customers { get; }
    DbSet<SalesDeal> SalesDeals { get; }
    DbSet<Invoice> Invoices { get; }
    DbSet<InvoiceLine> InvoiceLines { get; }
    DbSet<Vendor> Vendors { get; }
    DbSet<Bill> Bills { get; }
    DbSet<BillLine> BillLines { get; }
    DbSet<Payment> Payments { get; }
    DbSet<ExpenseClaim> ExpenseClaims { get; }
    DbSet<ExpenseLine> ExpenseLines { get; }
    DbSet<Budget> Budgets { get; }
    DbSet<AlertRule> AlertRules { get; }
    DbSet<SystemAlert> SystemAlerts { get; }
    DbSet<SystemModule> SystemModules { get; }
    DbSet<ModuleFeature> ModuleFeatures { get; }
    DbSet<ModuleTable> ModuleTables { get; }
    DbSet<ModuleTableColumn> ModuleTableColumns { get; }

    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
