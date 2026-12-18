using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

/// <summary>
/// Builds a portable, password-free snapshot of the complete ledger. The
/// snapshot is used by the desktop "Full Ledger Archive" export in both JSON and
/// Excel formats and is intentionally provider independent.
/// </summary>
public class LedgerArchiveService
{
    private readonly IFinLedgerDbContext _db;

    public LedgerArchiveService(IFinLedgerDbContext db) => _db = db;

    public async Task<LedgerArchive> BuildAsync(string generatedBy)
    {
        var departments = await _db.Departments.AsNoTracking()
            .OrderBy(d => d.DepartmentCode).ToListAsync();
        var users = await _db.Users.AsNoTracking()
            .OrderBy(u => u.UserID).ToListAsync();
        var periods = await _db.FiscalPeriods.AsNoTracking()
            .OrderBy(p => p.StartDate).ToListAsync();
        var accounts = await _db.ChartOfAccounts.AsNoTracking()
            .OrderBy(a => a.AccountCode).ToListAsync();
        var taxCodes = await _db.TaxCodes.AsNoTracking()
            .OrderBy(t => t.Code).ToListAsync();
        var journalEntries = await _db.JournalEntries.AsNoTracking()
            .Include(j => j.Lines)
            .OrderBy(j => j.JournalEntryID).ToListAsync();
        var customers = await _db.Customers.AsNoTracking()
            .OrderBy(c => c.CustomerCode).ToListAsync();
        var invoices = await _db.Invoices.AsNoTracking()
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .OrderBy(i => i.InvoiceNumber).ToListAsync();
        var vendors = await _db.Vendors.AsNoTracking()
            .OrderBy(v => v.VendorCode).ToListAsync();
        var bills = await _db.Bills.AsNoTracking()
            .Include(b => b.Lines)
            .Include(b => b.Payments)
            .OrderBy(b => b.BillNumber).ToListAsync();
        var payments = await _db.Payments.AsNoTracking()
            .OrderBy(p => p.PaymentNumber).ToListAsync();
        var claims = await _db.ExpenseClaims.AsNoTracking()
            .Include(c => c.Lines)
            .OrderBy(c => c.ClaimNumber).ToListAsync();
        var budgets = await _db.Budgets.AsNoTracking()
            .OrderBy(b => b.PeriodID).ThenBy(b => b.DepartmentID).ThenBy(b => b.AccountID)
            .ToListAsync();
        var alertRules = await _db.AlertRules.AsNoTracking()
            .OrderBy(r => r.RuleCode).ToListAsync();
        var systemAlerts = await _db.SystemAlerts.AsNoTracking()
            .OrderBy(a => a.AlertID).ToListAsync();
        var auditLogs = await _db.AuditLogs.AsNoTracking()
            .OrderBy(a => a.LogID).ToListAsync();

        var archiveJournalEntries = journalEntries.Select(j => new JournalEntryArchive(
            j.JournalEntryID,
            j.EntryNumber,
            j.PostingDate,
            j.Description,
            j.Status.ToString(),
            j.ReversesEntryID,
            j.UserID,
            j.Version,
            j.Lines.OrderBy(l => l.JournalLineID).Select(l => new JournalLineArchive(
                l.JournalLineID,
                l.AccountID,
                l.DepartmentID,
                l.Debit,
                l.Credit)).ToList())).ToList();

        var archiveInvoices = invoices.Select(i => new InvoiceArchive(
            i.InvoiceID,
            i.InvoiceNumber,
            i.CustomerID,
            i.IssueDate,
            i.DueDate,
            i.Status.ToString(),
            i.JournalEntryID,
            i.Version,
            i.Lines.OrderBy(l => l.InvoiceLineID).Select(l => new InvoiceLineArchive(
                l.InvoiceLineID,
                l.AccountID,
                l.TaxID,
                l.Description,
                l.Quantity,
                l.UnitPrice)).ToList(),
            i.Payments.OrderBy(p => p.PaymentID).Select(p => p.PaymentID).ToList())).ToList();

        var archiveBills = bills.Select(b => new BillArchive(
            b.BillID,
            b.BillNumber,
            b.VendorID,
            b.BillDate,
            b.DueDate,
            b.WithholdingTaxID,
            b.Status.ToString(),
            b.JournalEntryID,
            b.Version,
            b.Lines.OrderBy(l => l.BillLineID).Select(l => new BillLineArchive(
                l.BillLineID,
                l.AccountID,
                l.DepartmentID,
                l.TaxID,
                l.Description,
                l.Amount)).ToList(),
            b.Payments.OrderBy(p => p.PaymentID).Select(p => p.PaymentID).ToList())).ToList();

        var archiveClaims = claims.Select(c => new ExpenseClaimArchive(
            c.ClaimID,
            c.ClaimNumber,
            c.UserID,
            c.SubmissionDate,
            c.Status.ToString(),
            c.ApproverID,
            c.ApprovalNotes,
            c.JournalEntryID,
            c.Version,
            c.Lines.OrderBy(l => l.ExpenseLineID).Select(l => new ExpenseLineArchive(
                l.ExpenseLineID,
                l.AccountID,
                l.Amount,
                l.Description,
                l.ReceiptPath)).ToList())).ToList();

        var counts = new ArchiveCounts(
            departments.Count,
            users.Count,
            periods.Count,
            accounts.Count,
            taxCodes.Count,
            journalEntries.Count,
            archiveJournalEntries.Sum(j => j.Lines.Count),
            customers.Count,
            invoices.Count,
            vendors.Count,
            bills.Count,
            payments.Count,
            claims.Count,
            budgets.Count,
            alertRules.Count,
            systemAlerts.Count,
            auditLogs.Count);

        return new LedgerArchive(
            "FinLedger",
            GetSchemaVersion(),
            DateTime.UtcNow,
            generatedBy,
            counts,
            departments.Select(d => new DepartmentArchive(
                d.DepartmentID, d.DepartmentCode, d.DepartmentName, d.Status.ToString())).ToList(),
            users.Select(u => new UserArchive(
                u.UserID,
                u.FullName,
                u.UserName,
                u.Email,
                u.Role.ToString(),
                u.DepartmentID,
                u.Status.ToString(),
                u.FailedAttempts,
                u.LockedUntil,
                u.LastLoginAt,
                u.ThemePreference)).ToList(),
            periods.Select(p => new FiscalPeriodArchive(
                p.PeriodID, p.PeriodName, p.StartDate, p.EndDate, p.Status.ToString())).ToList(),
            accounts.Select(a => new ChartOfAccountArchive(
                a.AccountID,
                a.AccountCode,
                a.AccountName,
                a.AccountType.ToString(),
                a.ParentAccountID,
                a.Status.ToString())).ToList(),
            taxCodes.Select(t => new TaxCodeArchive(
                t.TaxID,
                t.Code,
                t.TaxName,
                t.TaxType.ToString(),
                t.Rate,
                t.AccountID,
                t.Status.ToString())).ToList(),
            archiveJournalEntries,
            customers.Select(c => new CustomerArchive(
                c.CustomerID,
                c.CustomerCode,
                c.CustomerName,
                c.TaxID,
                c.Email,
                c.ContactNo,
                c.Address,
                c.PaymentTerms,
                c.Status.ToString())).ToList(),
            archiveInvoices,
            vendors.Select(v => new VendorArchive(
                v.VendorID,
                v.VendorCode,
                v.VendorName,
                v.TaxID,
                v.Email,
                v.ContactNo,
                v.Address,
                v.PaymentTerms,
                v.Status.ToString())).ToList(),
            archiveBills,
            payments.Select(p => new PaymentArchive(
                p.PaymentID,
                p.PaymentNumber,
                p.PaymentDate,
                p.Amount,
                p.PaymentMethod,
                p.ReferenceNo,
                p.AccountID,
                p.InvoiceID,
                p.BillID,
                p.JournalEntryID)).ToList(),
            archiveClaims,
            budgets.Select(b => new BudgetArchive(
                b.BudgetID,
                b.PeriodID,
                b.AccountID,
                b.DepartmentID,
                b.BudgetAmount)).ToList(),
            alertRules.Select(r => new AlertRuleArchive(
                r.RuleID,
                r.RuleCode,
                r.RuleName,
                r.ThresholdValue,
                r.Severity.ToString(),
                r.TargetRole,
                r.Status.ToString())).ToList(),
            systemAlerts.Select(a => new SystemAlertArchive(
                a.AlertID,
                a.RuleID,
                a.UserID,
                a.Message,
                a.DetailsAndSuggestions,
                a.IsDismissed,
                a.DateCreated)).ToList(),
            auditLogs.Select(a => new AuditLogArchive(
                a.LogID,
                a.EntityName,
                a.EntityID,
                a.ActionType.ToString(),
                a.UserID,
                a.DateRecorded,
                a.OldValues,
                a.NewValues)).ToList());
    }

    private string GetSchemaVersion()
    {
        try
        {
            return _db.Database.GetMigrations().LastOrDefault() ?? "unversioned";
        }
        catch
        {
            return "unversioned";
        }
    }
}
