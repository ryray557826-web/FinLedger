using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Tests;

public class CoreAndSmartEngineTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly FinLedgerDbContext _db;

    public CoreAndSmartEngineTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var opts = new DbContextOptionsBuilder<FinLedgerDbContext>().UseSqlite(_conn).Options;
        _db = new FinLedgerDbContext(opts);
        DbSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public async Task Rejects_Unbalanced_And_Locked_Period_Postings()
    {
        var posting = new PostingService(_db);
        await Assert.ThrowsAsync<DomainException>(() => posting.PostEntryAsync(
            new(2026, 11, 16), "Unbalanced", 2,
            new[] { new JournalLineInput(1, null, 100m, 0m), new JournalLineInput(8, null, 0m, 90m) }));

        await Assert.ThrowsAsync<DomainException>(() => posting.PostEntryAsync(
            new(2026, 8, 15), "Locked Q3", 2,
            new[] { new JournalLineInput(1, null, 100m, 0m), new JournalLineInput(8, null, 0m, 100m) }));
    }

    [Fact]
    public async Task VendorBill_With_EWT_Computes_Exact_NetPayable()
    {
        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var expAcct = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");
        var ivat = await _db.TaxCodes.FirstAsync(t => t.Code == "IVAT12");
        var ewt2 = await _db.TaxCodes.FirstAsync(t => t.Code == "EWT2");

        var bill = new Bill
        {
            BillNumber = "BILL-TEST-01",
            VendorID = 1,
            BillDate = new(2026, 11, 10),
            DueDate = new(2026, 12, 10),
            WithholdingTaxID = ewt2.TaxID,
            Lines = { new BillLine { AccountID = expAcct.AccountID, DepartmentID = 1, TaxID = ivat.TaxID, Description = "Consulting", Amount = 100000m } }
        };
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();

        var je = await rp.PostBillAsync(bill.BillID, 2);
        var apCredit = je.Lines.Where(l => l.AccountID == _db.ChartOfAccounts.First(a => a.AccountCode == "2110").AccountID).Sum(l => l.Credit);
        Assert.Equal(110000m, apCredit); // 100,000 + 12,000 VAT - 2,000 EWT = 110,000
    }

    [Fact]
    public async Task TrialBalance_Always_Balances()
    {
        var tb = await new ReportingService(_db).GetTrialBalanceAsync();
        Assert.True(tb.Sum(r => r.TotalDebit) > 0);
        Assert.Equal(tb.Sum(r => r.TotalDebit), tb.Sum(r => r.TotalCredit));
    }

    [Fact]
    public void Regression_380k_To_460k_Projects_485k_And_103Pct_Overrun()
    {
        var reg = SmartEngineService.ComputeLinearRegression(new[] { 380000m, 400000m, 430000m, 460000m });
        Assert.Equal(27000, reg.Slope, 1);
        Assert.Equal(350000, reg.Intercept, 1);
        Assert.Equal(485000m, reg.Projection);
        Assert.NotNull(reg.RSquared);
        Assert.Equal(0.9918, reg.RSquared!.Value, 3);
        Assert.True((reg.Projection / 470000m * 100m) > 103m);
    }

    [Fact]
    public async Task WorkedCase_ITSoftwareSurge_Ranks_CloudHost_And_CLM0412()
    {
        var smart = new SmartEngineService(_db);
        var acct = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6120");
        var dept = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-IT");
        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        var q3 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q3 2026");

        var (top5, saving, _) = await smart.RankTopCostDriversAsync(acct.AccountID, dept.DepartmentID, q4, q3);
        Assert.Equal("CloudHost Inc.", top5[0].Driver);
        Assert.Equal(75.0m, top5[0].SharePct);
        Assert.Equal("Claim CLM-0412", top5[1].Driver);
        Assert.Equal(25.0m, top5[1].SharePct);
        Assert.Equal(90000m, saving);
    }

    [Fact]
    public async Task Invoice_Reversal_Offsets_Entry_And_Removes_Invoice_From_AR_Aging()
    {
        var posting = new PostingService(_db);
        var rp = new ReceivablesPayablesService(_db, posting);
        var customer = await _db.Customers.FirstAsync();
        var revenue = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "4100");
        var outputVat = await _db.TaxCodes.FirstAsync(t => t.Code == "OVAT12");

        var invoice = new Invoice
        {
            InvoiceNumber = "INV-REV-TEST-01",
            CustomerID = customer.CustomerID,
            IssueDate = new(2026, 11, 5),
            DueDate = new(2026, 12, 5),
            Lines =
            {
                new InvoiceLine
                {
                    AccountID = revenue.AccountID,
                    TaxID = outputVat.TaxID,
                    Description = "Reversal test",
                    Quantity = 1,
                    UnitPrice = 1200m
                }
            }
        };
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();

        var original = await rp.PostInvoiceAsync(invoice.InvoiceID, 2);
        var reversal = await rp.ReverseInvoiceAsync(
            invoice.InvoiceID, new(2026, 11, 20), 2, "Test reversal");

        _db.ChangeTracker.Clear();

        var reloaded = await _db.Invoices.FirstAsync(i => i.InvoiceID == invoice.InvoiceID);
        Assert.Equal(DocumentStatus.Reversed, reloaded.Status);
        Assert.Equal(original.JournalEntryID, reversal.ReversesEntryID);

        var entries = await _db.JournalEntries
            .Include(j => j.Lines)
            .Where(j => j.JournalEntryID == original.JournalEntryID
                || j.JournalEntryID == reversal.JournalEntryID)
            .ToListAsync();
        Assert.Equal(
            entries.Sum(e => e.Lines.Sum(l => l.Debit)),
            entries.Sum(e => e.Lines.Sum(l => l.Credit)));

        var aging = await new ReportingService(_db).GetArAgingAsync(new(2026, 12, 1));
        Assert.DoesNotContain(aging, r => r.DocumentNumber == invoice.InvoiceNumber);
    }

    [Fact]
    public async Task Bill_Reversal_Persists_EWT_RoundTrip_And_Removes_It_From_Reports()
    {
        var posting = new PostingService(_db);
        var rp = new ReceivablesPayablesService(_db, posting);
        var vendor = await _db.Vendors.FirstAsync();
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");
        var inputVat = await _db.TaxCodes.FirstAsync(t => t.Code == "IVAT12");
        var ewt2 = await _db.TaxCodes.FirstAsync(t => t.Code == "EWT2");
        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");

        var bill = new Bill
        {
            BillNumber = "BILL-REV-TEST-01",
            VendorID = vendor.VendorID,
            BillDate = new(2026, 11, 6),
            DueDate = new(2026, 12, 6),
            WithholdingTaxID = ewt2.TaxID,
            Lines =
            {
                new BillLine
                {
                    AccountID = expense.AccountID,
                    DepartmentID = 1,
                    TaxID = inputVat.TaxID,
                    Description = "Reversal test",
                    Amount = 100000m
                }
            }
        };
        _db.Bills.Add(bill);
        await _db.SaveChangesAsync();

        var original = await rp.PostBillAsync(bill.BillID, 2);
        var apAccount = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "2110");
        Assert.Equal(110000m, original.Lines
            .Where(l => l.AccountID == apAccount.AccountID)
            .Sum(l => l.Credit));

        _db.ChangeTracker.Clear();
        var reloaded = await _db.Bills
            .Include(b => b.WithholdingTax)
            .FirstAsync(b => b.BillID == bill.BillID);
        Assert.Equal(ewt2.TaxID, reloaded.WithholdingTaxID);
        Assert.Equal("EWT2", reloaded.WithholdingTax!.Code);

        var reversal = await rp.ReverseBillAsync(
            bill.BillID, new(2026, 11, 21), 2, "Test reversal");
        Assert.Equal(original.JournalEntryID, reversal.ReversesEntryID);

        _db.ChangeTracker.Clear();

        var aging = await new ReportingService(_db).GetApAgingAsync(new(2026, 12, 1));
        Assert.DoesNotContain(aging, r => r.DocumentNumber == bill.BillNumber);

        var taxSummary = await new ReportingService(_db).GetTaxSummaryAsync(q4.PeriodID);
        Assert.False(taxSummary.WithholdingByCode.ContainsKey("EWT2"));
    }

    [Fact]
    public async Task Posted_Payment_Prevents_Invoice_Reversal()
    {
        var posting = new PostingService(_db);
        var rp = new ReceivablesPayablesService(_db, posting);
        var customer = await _db.Customers.FirstAsync();
        var revenue = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "4100");
        var zeroTax = await _db.TaxCodes.FirstAsync(t => t.Code == "ZERO");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");

        var invoice = new Invoice
        {
            InvoiceNumber = "INV-PAID-REV-TEST-01",
            CustomerID = customer.CustomerID,
            IssueDate = new(2026, 11, 7),
            DueDate = new(2026, 12, 7),
            Lines =
            {
                new InvoiceLine
                {
                    AccountID = revenue.AccountID,
                    TaxID = zeroTax.TaxID,
                    Description = "Paid reversal test",
                    Quantity = 1,
                    UnitPrice = 500m
                }
            }
        };
        _db.Invoices.Add(invoice);
        await _db.SaveChangesAsync();
        await rp.PostInvoiceAsync(invoice.InvoiceID, 2);
        await rp.RecordPaymentAsync(
            new(2026, 11, 10), 100m, "Bank Transfer", cash.AccountID, 2,
            invoiceId: invoice.InvoiceID, referenceNo: "REV-GUARD");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            rp.ReverseInvoiceAsync(invoice.InvoiceID, new(2026, 11, 22), 2, "Should fail"));
        Assert.Contains("posted payments", ex.Message, StringComparison.OrdinalIgnoreCase);

        _db.ChangeTracker.Clear();
        var reloaded = await _db.Invoices.FirstAsync(i => i.InvoiceID == invoice.InvoiceID);
        Assert.Equal(DocumentStatus.Posted, reloaded.Status);
    }

    [Fact]
    public async Task Expense_Claim_Workflow_Creates_Submits_And_Approves_With_Posting()
    {
        var svc = new ExpenseBudgetService(_db, new PostingService(_db));
        var user = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");

        var draft = await svc.CreateClaimAsync(
            user.UserID,
            new(2026, 11, 24),
            new[] { new ExpenseLineInput(expense.AccountID, 250m, "Taxi fare") },
            submit: false);

        Assert.Equal(ClaimStatus.Draft, draft.Status);
        Assert.StartsWith("CLM-2026-", draft.ClaimNumber);

        await svc.SubmitClaimAsync(draft.ClaimID, user.UserID);
        _db.ChangeTracker.Clear();
        var submitted = await _db.ExpenseClaims.FirstAsync(c => c.ClaimID == draft.ClaimID);
        Assert.Equal(ClaimStatus.Submitted, submitted.Status);

        var entry = await svc.ApproveClaimAsync(
            draft.ClaimID, user.UserID, new(2026, 11, 25), "Approved in test");

        _db.ChangeTracker.Clear();
        var approved = await _db.ExpenseClaims.FirstAsync(c => c.ClaimID == draft.ClaimID);
        Assert.Equal(ClaimStatus.Approved, approved.Status);
        Assert.Equal(entry.JournalEntryID, approved.JournalEntryID);
        Assert.Equal(user.UserID, approved.ApproverID);

        var lines = await _db.JournalLines
            .Where(l => l.JournalEntryID == entry.JournalEntryID)
            .ToListAsync();
        Assert.Equal(250m, lines.Where(l => l.AccountID == expense.AccountID).Sum(l => l.Debit));
        Assert.Equal(250m, lines.Where(l => l.AccountID == cash.AccountID).Sum(l => l.Credit));
    }

    [Fact]
    public async Task Expense_Claim_Rejection_Requires_Notes_And_Only_Applies_To_Submitted_Claims()
    {
        var svc = new ExpenseBudgetService(_db, new PostingService(_db));
        var user = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");

        var claim = await svc.CreateClaimAsync(
            user.UserID,
            new(2026, 11, 26),
            new[] { new ExpenseLineInput(expense.AccountID, 75m, "Parking") },
            submit: true);

        await Assert.ThrowsAsync<DomainException>(() =>
            svc.RejectClaimAsync(claim.ClaimID, user.UserID, " "));

        await svc.RejectClaimAsync(claim.ClaimID, user.UserID, "Missing receipt");

        _db.ChangeTracker.Clear();
        var rejected = await _db.ExpenseClaims.FirstAsync(c => c.ClaimID == claim.ClaimID);
        Assert.Equal(ClaimStatus.Rejected, rejected.Status);
        Assert.Equal("Missing receipt", rejected.ApprovalNotes);
    }

    [Fact]
    public async Task Budget_Save_Update_Copy_Delete_Raises_Alerts_And_Audits()
    {
        var smart = new SmartEngineService(_db);
        var svc = new BudgetService(_db, smart);
        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        var q1 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q1 2027");
        var it = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-IT");
        var account = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6120");
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        var existing = await _db.Budgets.FirstAsync(b =>
            b.PeriodID == q4.PeriodID
            && b.AccountID == account.AccountID
            && b.DepartmentID == it.DepartmentID);

        await svc.SaveBudgetAsync(
            existing.BudgetID,
            q4.PeriodID,
            it.DepartmentID,
            account.AccountID,
            500000m,
            actor.UserID);

        _db.ChangeTracker.Clear();

        var exceeded = await _db.SystemAlerts
            .Include(a => a.Rule)
            .Where(a => a.UserID == manager.UserID
                && a.Rule.RuleCode == "BUDGET_EXCEEDED"
                && a.Message.Contains("104.0%"))
            .ToListAsync();
        Assert.Single(exceeded);

        var updateAudit = await _db.AuditLogs.FirstAsync(a =>
            a.EntityName == "BUDGETS"
            && a.EntityID == existing.BudgetID.ToString()
            && a.ActionType == AuditActionType.Update);
        Assert.Contains("600000", updateAudit.OldValues);
        Assert.Contains("500000", updateAudit.NewValues);

        var copied = await svc.CopyFromPreviousPeriodAsync(q1.PeriodID, actor.UserID);
        Assert.Equal(1, copied);

        _db.ChangeTracker.Clear();
        var copiedBudget = await _db.Budgets.FirstAsync(b =>
            b.PeriodID == q1.PeriodID
            && b.AccountID == account.AccountID
            && b.DepartmentID == it.DepartmentID);
        Assert.Equal(500000m, copiedBudget.BudgetAmount);

        var copyAudit = await _db.AuditLogs.FirstAsync(a =>
            a.EntityName == "BUDGETS"
            && a.EntityID == q1.PeriodID.ToString()
            && a.ActionType == AuditActionType.Insert);
        Assert.Contains("CopiedCount", copyAudit.NewValues);

        await svc.DeleteBudgetAsync(copiedBudget.BudgetID, actor.UserID);

        _db.ChangeTracker.Clear();
        Assert.False(await _db.Budgets.AnyAsync(b => b.BudgetID == copiedBudget.BudgetID));
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "BUDGETS"
            && a.EntityID == copiedBudget.BudgetID.ToString()
            && a.ActionType == AuditActionType.Delete));
    }

    [Fact]
    public async Task Posting_Expense_Into_Budget_Raises_Alert_After_Commit_And_Deduplicates()
    {
        var smart = new SmartEngineService(_db);
        var posting = new PostingService(_db, smart);
        var it = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-IT");
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6120");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        await posting.PostEntryAsync(
            new(2026, 11, 28),
            "Budget alert posting test",
            actor.UserID,
            new[]
            {
                new JournalLineInput(expense.AccountID, it.DepartmentID, 100000m, 0m),
                new JournalLineInput(cash.AccountID, null, 0m, 100000m)
            });

        const string message =
            "Budget Exceeded (103.3%): IT & Cloud Infra - Software Subscriptions";

        Assert.Single(await _db.SystemAlerts
            .Where(a => a.UserID == manager.UserID && a.Message == message)
            .ToListAsync());

        await smart.EvaluateForDateAsync(new(2026, 11, 28));

        Assert.Single(await _db.SystemAlerts
            .Where(a => a.UserID == manager.UserID && a.Message == message)
            .ToListAsync());
    }

    [Fact]
    public async Task Dismissed_Alert_Is_Not_Recreated_By_Next_Smart_Engine_Cycle()
    {
        var smart = new SmartEngineService(_db);
        var posting = new PostingService(_db, smart);
        var it = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-IT");
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6120");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        await posting.PostEntryAsync(
            new(2026, 11, 28),
            "Dismissed alert resurrection test",
            actor.UserID,
            new[]
            {
                new JournalLineInput(expense.AccountID, it.DepartmentID, 100000m, 0m),
                new JournalLineInput(cash.AccountID, null, 0m, 100000m)
            });

        const string message =
            "Budget Exceeded (103.3%): IT & Cloud Infra - Software Subscriptions";

        var alert = await _db.SystemAlerts.SingleAsync(a =>
            a.UserID == manager.UserID && a.Message == message);

        await smart.DismissAlertAsync(alert.AlertID, manager.UserID);
        _db.ChangeTracker.Clear();

        // Simulate the 15-minute background runner re-evaluating the same period.
        await smart.EvaluateForDateAsync(new(2026, 11, 28));

        var surviving = await _db.SystemAlerts
            .Where(a => a.UserID == manager.UserID && a.Message == message)
            .ToListAsync();
        Assert.Single(surviving);
        Assert.Equal("Yes", surviving[0].IsDismissed);
    }

    [Fact]
    public async Task Claim_Approval_Raises_Budget_Alert_After_Commit()
    {
        var smart = new SmartEngineService(_db);
        var posting = new PostingService(_db, smart);
        var svc = new ExpenseBudgetService(_db, posting, smart);
        var clerk = await _db.Users.FirstAsync(u => u.UserName == "clerk");
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6120");

        var claim = await svc.CreateClaimAsync(
            clerk.UserID,
            new(2026, 11, 29),
            new[] { new ExpenseLineInput(expense.AccountID, 100000m, "Cloud training") },
            submit: true);

        await svc.ApproveClaimAsync(
            claim.ClaimID, manager.UserID, new(2026, 11, 29), "Approved in test");

        Assert.Single(await _db.SystemAlerts
            .Where(a => a.UserID == manager.UserID
                && a.Message ==
                    "Budget Exceeded (103.3%): IT & Cloud Infra - Software Subscriptions")
            .ToListAsync());
    }

    [Fact]
    public async Task Auditor_Write_Attempt_Is_Blocked_And_Audited()
    {
        var auth = new AuthService(_db);
        var auditor = await _db.Users.FirstAsync(u => u.UserName == "auditor");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            auth.EnforceAccessAsync(auditor, isWrite: true, UserRole.Accountant));

        Assert.Equal(403, ex.StatusCode);
        var entry = await _db.AuditLogs.SingleAsync(a =>
            a.EntityName == "SECURITY_POLICY"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == auditor.UserID);
        Assert.Contains("Auditor role is strictly read-only", entry.NewValues);
    }

    [Fact]
    public async Task User_Administration_Requires_SuperAdmin_And_Keeps_An_Active_Admin()
    {
        var svc = new UsersAdminService(_db);
        var admin = await _db.Users.FirstAsync(u => u.UserName == "superadmin");
        var accountant = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var financeDept = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-FIN");

        var denied = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CreateAsync(
                "temp.user",
                "Temp User",
                "temp@finledger.local",
                UserRole.OfficeClerk,
                financeDept.DepartmentID,
                "password",
                accountant.UserID));

        Assert.Contains("SuperAdmin", denied.Message);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == accountant.UserID));

        var created = await svc.CreateAsync(
            "temp.user",
            "Temp User",
            "temp@finledger.local",
            UserRole.OfficeClerk,
            financeDept.DepartmentID,
            "password",
            admin.UserID);

        Assert.Equal(RecordStatus.Active, created.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "USERS"
            && a.EntityID == created.UserID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await svc.UpdateAsync(
            created.UserID,
            "Temp User Updated",
            "temp.updated@finledger.local",
            UserRole.FinanceManager,
            financeDept.DepartmentID,
            newPassword: null,
            admin.UserID);

        _db.ChangeTracker.Clear();
        var reloaded = await _db.Users.FirstAsync(u => u.UserID == created.UserID);
        Assert.Equal(UserRole.FinanceManager, reloaded.Role);
        Assert.Equal("Temp User Updated", reloaded.FullName);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "USERS"
            && a.EntityID == created.UserID.ToString()
            && a.ActionType == AuditActionType.Update));

        var selfDemotion = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.UpdateAsync(
                admin.UserID,
                admin.FullName,
                admin.Email,
                UserRole.Auditor,
                admin.DepartmentID,
                newPassword: null,
                admin.UserID));
        Assert.Contains("At least one active SuperAdmin", selfDemotion.Message);

        // Simulate a temporary sign-in lock, then unlock it.
        var lockedUser = await _db.Users.FirstAsync(u => u.UserID == created.UserID);
        lockedUser.FailedAttempts = 5;
        lockedUser.LockedUntil = DateTime.UtcNow.AddMinutes(15);
        await _db.SaveChangesAsync();

        var unlocked = await svc.UnlockAsync(created.UserID, admin.UserID);
        Assert.True(unlocked);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "USERS"
            && a.EntityID == created.UserID.ToString()
            && a.NewValues!.Contains("Unlocked")));

        _db.ChangeTracker.Clear();
        var afterUnlock = await _db.Users.FirstAsync(u => u.UserID == created.UserID);
        Assert.Equal(0, afterUnlock.FailedAttempts);
        Assert.Null(afterUnlock.LockedUntil);

        // Nothing to unlock the second time, so the service reports it instead
        // of silently writing another audit row.
        Assert.False(await svc.UnlockAsync(created.UserID, admin.UserID));
    }

    [Fact]
    public async Task Fiscal_Period_Service_Requires_Admin_And_Protects_Locked_And_Posted_Periods()
    {
        var svc = new FiscalPeriodService(_db);
        var admin = await _db.Users.FirstAsync(u => u.UserName == "superadmin");
        var accountant = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var q3 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q3 2026");
        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");

        var denied = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CreateAsync("Q2 2027", new(2027, 4, 1), new(2027, 6, 30), accountant.UserID));
        Assert.Contains("SuperAdmin", denied.Message);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "FISCAL_PERIODS"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == accountant.UserID));

        var created = await svc.CreateAsync(
            "Q2 2027", new(2027, 4, 1), new(2027, 6, 30), admin.UserID);
        Assert.Equal(FiscalPeriodStatus.Open, created.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "FISCAL_PERIODS"
            && a.EntityID == created.PeriodID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CreateAsync("Q2 2027 Duplicate", new(2027, 6, 1), new(2027, 7, 31), admin.UserID));

        await svc.UpdateAsync(
            created.PeriodID,
            "Q2 FY2027",
            new(2027, 4, 1),
            new(2027, 6, 30),
            admin.UserID);

        _db.ChangeTracker.Clear();
        Assert.Equal("Q2 FY2027",
            (await _db.FiscalPeriods.FirstAsync(p => p.PeriodID == created.PeriodID)).PeriodName);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.UpdateAsync(
                q3.PeriodID,
                q3.PeriodName,
                q3.StartDate,
                q3.EndDate,
                admin.UserID));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.UpdateAsync(
                q4.PeriodID,
                q4.PeriodName,
                new(2026, 9, 1),
                q4.EndDate,
                admin.UserID));

        await svc.ToggleLockAsync(created.PeriodID, admin.UserID);
        _db.ChangeTracker.Clear();
        Assert.Equal(FiscalPeriodStatus.Locked,
            (await _db.FiscalPeriods.FirstAsync(p => p.PeriodID == created.PeriodID)).Status);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.UpdateAsync(
                created.PeriodID,
                "Q2 FY2027",
                new(2027, 4, 1),
                new(2027, 6, 30),
                admin.UserID));
    }

    [Fact]
    public async Task Customer_And_Vendor_Services_Validate_Unique_Codes_And_Audit_Toggles()
    {
        var customers = new CustomersService(_db);
        var vendors = new VendorsService(_db);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        var customer = await customers.CreateAsync(
            "CUST-T-01", "Test Customer", "test@customer.local",
            "123-456-789-000", null, null, 30, actor.UserID);
        Assert.Equal(RecordStatus.Active, customer.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "CUSTOMERS"
            && a.EntityID == customer.CustomerID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            customers.CreateAsync(
                "CUST-T-01", "Duplicate", null, "123-456-789-000", null, null, 30, actor.UserID));

        await customers.UpdateAsync(
            customer.CustomerID, "CUST-T-01", "Test Customer Renamed",
            "test@customer.local", "123-456-789-000", null, null, 45, actor.UserID);
        Assert.Equal("Test Customer Renamed", customer.CustomerName);
        Assert.Equal(45, customer.PaymentTerms);

        var toggledCustomer = await customers.ToggleStatusAsync(customer.CustomerID, actor.UserID);
        Assert.Equal(RecordStatus.Inactive, toggledCustomer.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "CUSTOMERS"
            && a.EntityID == customer.CustomerID.ToString()
            && a.ActionType == AuditActionType.Update));

        var vendor = await vendors.CreateAsync(
            "VEND-T-01", "Test Vendor", null, "987-654-321-000", null, null, 30, actor.UserID);
        Assert.Equal(RecordStatus.Active, vendor.Status);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            vendors.CreateAsync(
                "VEND-T-01", "Duplicate", null, "987-654-321-000", null, null, 30, actor.UserID));

        var toggledVendor = await vendors.ToggleStatusAsync(vendor.VendorID, actor.UserID);
        Assert.Equal(RecordStatus.Inactive, toggledVendor.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "VENDORS"
            && a.EntityID == vendor.VendorID.ToString()
            && a.ActionType == AuditActionType.Update));
    }

    [Fact]
    public async Task Account_And_TaxCode_Services_Validate_And_Persist_Changes()
    {
        var accounts = new ChartOfAccountsService(_db);
        var taxCodes = new TaxCodesService(_db);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        var account = await accounts.CreateAsync(
            "7999", "Test Account", AccountType.Expense, actor.UserID);
        Assert.Equal(AccountType.Expense, account.AccountType);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            accounts.CreateAsync("7999", "Duplicate", AccountType.Expense, actor.UserID));

        await accounts.UpdateAsync(
            account.AccountID, "7999", "Test Account Updated",
            AccountType.Revenue, actor.UserID);
        Assert.Equal(AccountType.Revenue, account.AccountType);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "CHART_OF_ACCOUNTS"
            && a.EntityID == account.AccountID.ToString()
            && a.ActionType == AuditActionType.Update));

        var taxCode = await taxCodes.CreateAsync(
            "testvat9", "Test VAT", TaxType.OutputVAT, 12m, account.AccountID, actor.UserID);
        Assert.Equal("TESTVAT9", taxCode.Code);
        Assert.Equal(account.AccountID, taxCode.AccountID);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            taxCodes.CreateAsync(
                "testvat9", "Duplicate", TaxType.OutputVAT, 12m, null, actor.UserID));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            taxCodes.CreateAsync(
                "RATEBAD", "Bad Rate", TaxType.OutputVAT, 101m, null, actor.UserID));

        await taxCodes.UpdateAsync(
            taxCode.TaxID, "testvat9", "Test VAT Updated",
            TaxType.InputVAT, 5m, null, actor.UserID);
        Assert.Equal(5m, taxCode.Rate);
        Assert.Null(taxCode.AccountID);

        var toggled = await taxCodes.ToggleStatusAsync(taxCode.TaxID, actor.UserID);
        Assert.Equal(RecordStatus.Inactive, toggled.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "TAX_CODES"
            && a.EntityID == taxCode.TaxID.ToString()
            && a.ActionType == AuditActionType.Update));
    }

    [Fact]
    public async Task Department_Service_Validates_Unique_Code_And_Audits_Changes()
    {
        var departments = new DepartmentsService(_db);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        var dept = await departments.CreateAsync("DEPT-T-01", "Test Department", actor.UserID);
        Assert.Equal(RecordStatus.Active, dept.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "DEPARTMENTS"
            && a.EntityID == dept.DepartmentID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            departments.CreateAsync("DEPT-T-01", "Duplicate", actor.UserID));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            departments.CreateAsync(" ", "Missing Code", actor.UserID));

        await departments.UpdateAsync(
            dept.DepartmentID, "DEPT-T-01", "Test Department Renamed", actor.UserID);
        Assert.Equal("Test Department Renamed", dept.DepartmentName);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "DEPARTMENTS"
            && a.EntityID == dept.DepartmentID.ToString()
            && a.ActionType == AuditActionType.Update));

        var toggled = await departments.ToggleStatusAsync(dept.DepartmentID, actor.UserID);
        Assert.Equal(RecordStatus.Inactive, toggled.Status);
    }

    [Fact]
    public async Task Draft_Invoice_And_Bill_Creation_Assigns_Numbers_And_Audits()
    {
        var smart = new SmartEngineService(_db);
        var posting = new PostingService(_db, smart);
        var svc = new ReceivablesPayablesService(_db, posting, smart);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var customer = await _db.Customers.FirstAsync(c => c.Status == RecordStatus.Active);
        var vendor = await _db.Vendors.FirstAsync(v => v.Status == RecordStatus.Active);

        var invoice = await svc.CreateDraftInvoiceAsync(
            customer.CustomerID, new(2026, 12, 1), new(2026, 12, 31), actor.UserID);
        Assert.StartsWith("INV-", invoice.InvoiceNumber);
        Assert.Equal(DocumentStatus.Draft, invoice.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "Invoice"
            && a.EntityID == invoice.InvoiceID.ToString()
            && a.ActionType == AuditActionType.Insert));

        var bill = await svc.CreateDraftBillAsync(
            vendor.VendorID, new(2026, 12, 1), new(2026, 12, 31), actor.UserID);
        Assert.StartsWith("BILL-", bill.BillNumber);
        Assert.Equal(DocumentStatus.Draft, bill.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "Bill"
            && a.EntityID == bill.BillID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<DomainException>(() =>
            svc.CreateDraftInvoiceAsync(
                customer.CustomerID, new(2026, 12, 31), new(2026, 12, 1), actor.UserID));
    }

    [Fact]
    public async Task Inactive_Actor_Cannot_Post_Journal_And_Denial_Is_Audited()
    {
        var posting = new PostingService(_db);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        actor.Status = RecordStatus.Inactive;
        await _db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => posting.PostEntryAsync(
            new(2026, 11, 30),
            "Inactive actor posting attempt",
            actor.UserID,
            new[]
            {
                new JournalLineInput(1, null, 100m, 0m),
                new JournalLineInput(8, null, 0m, 100m)
            }));

        Assert.Equal(403, ex.StatusCode);
        Assert.False(await _db.JournalEntries.AnyAsync(
            j => j.Description == "Inactive actor posting attempt"));
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "JOURNAL_ENTRIES"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == actor.UserID));
    }

    [Fact]
    public async Task Inactive_Actor_Cannot_Write_Budgets_Or_Create_Draft_Invoices()
    {
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        actor.Status = RecordStatus.Inactive;
        await _db.SaveChangesAsync();

        var budgetService = new BudgetService(_db, new SmartEngineService(_db));
        var budget = await _db.Budgets.FirstAsync();
        await Assert.ThrowsAsync<DomainException>(() =>
            budgetService.DeleteBudgetAsync(budget.BudgetID, actor.UserID));
        Assert.True(await _db.Budgets.AnyAsync(b => b.BudgetID == budget.BudgetID));

        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var customer = await _db.Customers.FirstAsync(c => c.Status == RecordStatus.Active);
        await Assert.ThrowsAsync<DomainException>(() => rp.CreateDraftInvoiceAsync(
            customer.CustomerID,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            actor.UserID));

        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "BUDGETS"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == actor.UserID));
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "INVOICES"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == actor.UserID));
    }

    [Fact]
    public async Task Draft_Invoice_Update_And_Void_Persist_Lines_And_Audit()
    {
        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var customer = await _db.Customers.FirstAsync(c => c.Status == RecordStatus.Active);
        var revenue = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "4100");
        var tax = await _db.TaxCodes.FirstAsync(t => t.Code == "OVAT12");

        var invoice = await rp.CreateDraftInvoiceAsync(
            customer.CustomerID,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            actor.UserID);

        var updated = await rp.UpdateDraftInvoiceAsync(
            invoice.InvoiceID,
            customer.CustomerID,
            new DateOnly(2026, 12, 2),
            new DateOnly(2027, 1, 2),
            new[]
            {
                new InvoiceLineInput(
                    revenue.AccountID, tax.TaxID, "Updated consulting line", 2m, 500m)
            },
            actor.UserID);

        Assert.Single(updated.Lines);
        Assert.Equal(2m, updated.Lines[0].Quantity);
        Assert.Equal(500m, updated.Lines[0].UnitPrice);
        Assert.Equal(new DateOnly(2027, 1, 2), updated.DueDate);

        _db.ChangeTracker.Clear();
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "INVOICES"
            && a.EntityID == invoice.InvoiceID.ToString()
            && a.ActionType == AuditActionType.Update));

        var voided = await rp.VoidDraftInvoiceAsync(invoice.InvoiceID, actor.UserID);
        Assert.Equal(DocumentStatus.Void, voided.Status);

        _db.ChangeTracker.Clear();
        Assert.Equal(DocumentStatus.Void, await _db.Invoices
            .Where(i => i.InvoiceID == invoice.InvoiceID)
            .Select(i => i.Status)
            .SingleAsync());
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "INVOICES"
            && a.EntityID == invoice.InvoiceID.ToString()
            && a.ActionType == AuditActionType.Delete));
    }

    [Fact]
    public async Task Draft_Bill_Update_And_Void_Persist_Withholding_And_Audit()
    {
        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var vendor = await _db.Vendors.FirstAsync(v => v.Status == RecordStatus.Active);
        var expense = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "6140");
        var department = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-FIN");
        var tax = await _db.TaxCodes.FirstAsync(t => t.Code == "IVAT12");
        var ewt = await _db.TaxCodes.FirstAsync(t => t.Code == "EWT2");

        var bill = await rp.CreateDraftBillAsync(
            vendor.VendorID,
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 31),
            actor.UserID);

        var updated = await rp.UpdateDraftBillAsync(
            bill.BillID,
            vendor.VendorID,
            new DateOnly(2026, 12, 2),
            new DateOnly(2027, 1, 2),
            ewt.TaxID,
            new[]
            {
                new BillLineInput(
                    expense.AccountID,
                    department.DepartmentID,
                    tax.TaxID,
                    "Updated bill line",
                    1200m)
            },
            actor.UserID);

        Assert.Single(updated.Lines);
        Assert.Equal(1200m, updated.Lines[0].Amount);
        Assert.Equal(ewt.TaxID, updated.WithholdingTaxID);

        _db.ChangeTracker.Clear();
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "BILLS"
            && a.EntityID == bill.BillID.ToString()
            && a.ActionType == AuditActionType.Update));

        var voided = await rp.VoidDraftBillAsync(bill.BillID, actor.UserID);
        Assert.Equal(DocumentStatus.Void, voided.Status);

        _db.ChangeTracker.Clear();
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "BILLS"
            && a.EntityID == bill.BillID.ToString()
            && a.ActionType == AuditActionType.Delete));
    }

    [Fact]
    public async Task AuthService_Locks_Account_After_Five_Failed_Attempts()
    {
        var auth = new AuthService(_db);
        var now = new DateTime(2026, 12, 6, 8, 0, 0, DateTimeKind.Utc);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failure = await Assert.ThrowsAsync<DomainException>(
                () => auth.LoginAsync("clerk", "wrong-password", now));
            Assert.Equal(401, failure.StatusCode);
        }

        var locked = await Assert.ThrowsAsync<DomainException>(
            () => auth.LoginAsync("clerk", "wrong-password", now));
        Assert.Equal(403, locked.StatusCode);
        Assert.Contains("locked", locked.Message, StringComparison.OrdinalIgnoreCase);

        _db.ChangeTracker.Clear();
        var user = await _db.Users.FirstAsync(u => u.UserName == "clerk");
        Assert.Equal(5, user.FailedAttempts);
        Assert.Equal(now.AddMinutes(15), user.LockedUntil);

        var stillLocked = await Assert.ThrowsAsync<DomainException>(
            () => auth.LoginAsync("clerk", "password", now.AddMinutes(1)));
        Assert.Equal(403, stillLocked.StatusCode);

        var unlockedByExpiry = await auth.LoginAsync(
            "clerk", "password", now.AddMinutes(16));
        Assert.Equal(0, unlockedByExpiry.FailedAttempts);
        Assert.Null(unlockedByExpiry.LockedUntil);
    }

    [Fact]
    public async Task Auditor_Master_Data_Write_Is_Denied_And_Audited()
    {
        var auditor = await _db.Users.FirstAsync(u => u.UserName == "auditor");
        var customers = new CustomersService(_db);

        var denied = await Assert.ThrowsAsync<DomainException>(() =>
            customers.CreateAsync(
                "CUST-AUD-01",
                "Auditor Attempt",
                "auditor@example.test",
                null,
                null,
                null,
                30,
                auditor.UserID));

        Assert.Equal(403, denied.StatusCode);
        Assert.Equal("Auditor role is strictly read-only.", denied.Message);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "CUSTOMERS"
            && a.EntityID == auditor.UserID.ToString()
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == auditor.UserID));
        Assert.False(await _db.Customers.AnyAsync(c => c.CustomerCode == "CUST-AUD-01"));
    }

    [Fact]
    public async Task Inactive_Actor_Cannot_Write_Master_Data_And_Denial_Is_Audited()
    {
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        actor.Status = RecordStatus.Inactive;
        await _db.SaveChangesAsync();

        var departments = new DepartmentsService(_db);
        var denied = await Assert.ThrowsAsync<DomainException>(() =>
            departments.CreateAsync("DEPT-INACTIVE-01", "Inactive Attempt", actor.UserID));

        Assert.Equal(403, denied.StatusCode);
        Assert.False(await _db.Departments.AnyAsync(d => d.DepartmentCode == "DEPT-INACTIVE-01"));
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "DEPARTMENTS"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == actor.UserID));
    }

    [Fact]
    public async Task Alert_Dismissal_Is_Role_Gated_And_Writes_Audit_Trail()
    {
        var smart = new SmartEngineService(_db);
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var auditor = await _db.Users.FirstAsync(u => u.UserName == "auditor");
        var rule = await _db.AlertRules.FirstAsync();

        var alert = new SystemAlert
        {
            RuleID = rule.RuleID,
            UserID = manager.UserID,
            Message = "Dismissal audit test alert",
            DetailsAndSuggestions = "{}",
            IsDismissed = "No"
        };
        _db.SystemAlerts.Add(alert);
        await _db.SaveChangesAsync();

        var denied = await Assert.ThrowsAsync<DomainException>(
            () => smart.DismissAlertAsync(alert.AlertID, auditor.UserID));
        Assert.Equal(403, denied.StatusCode);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "SYSTEM_ALERTS"
            && a.ActionType == AuditActionType.UnauthorizedWrite
            && a.UserID == auditor.UserID));

        var dismissed = await smart.DismissAlertAsync(alert.AlertID, manager.UserID);
        Assert.Equal("Yes", dismissed.IsDismissed);

        _db.ChangeTracker.Clear();
        Assert.Equal("Yes", (await _db.SystemAlerts
            .FirstAsync(a => a.AlertID == alert.AlertID)).IsDismissed);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "SYSTEM_ALERTS"
            && a.EntityID == alert.AlertID.ToString()
            && a.ActionType == AuditActionType.Update
            && a.UserID == manager.UserID));
    }

    [Fact]
    public async Task Alert_Rule_Threshold_Update_Requires_Admin_And_Is_Audited()
    {
        var smart = new SmartEngineService(_db);
        var manager = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var accountant = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var rule = await _db.AlertRules.FirstAsync();

        var denied = await Assert.ThrowsAsync<DomainException>(() =>
            smart.UpdateAlertRuleThresholdAsync(rule.RuleID, rule.ThresholdValue + 5m, accountant.UserID));
        Assert.Equal(403, denied.StatusCode);

        var original = rule.ThresholdValue;
        var updated = await smart.UpdateAlertRuleThresholdAsync(
            rule.RuleID, original + 5m, manager.UserID);

        Assert.Equal(original + 5m, updated.ThresholdValue);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "ALERT_RULES"
            && a.EntityID == rule.RuleID.ToString()
            && a.ActionType == AuditActionType.Update
            && a.UserID == manager.UserID));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Regression_With_Fewer_Than_Two_Points_Is_Flagged_Insufficient(int count)
    {
        var values = Enumerable.Range(1, count).Select(i => i * 100m).ToList();
        var result = SmartEngineService.ComputeLinearRegression(values);

        Assert.True(result.InsufficientData);
        Assert.Equal(count, result.N);
        Assert.Null(result.RSquared);
    }

    [Fact]
    public void Regression_With_Two_Points_Computes_A_Line_And_Is_Still_Flagged_Low_Confidence()
    {
        var result = SmartEngineService.ComputeLinearRegression(new[] { 380000m, 460000m });

        Assert.False(result.InsufficientData);
        Assert.Equal(2, result.N);
        Assert.Equal(80000d, result.Slope, 3);
        Assert.True(result.LowConfidence);
    }

    [Fact]
    public async Task FindPeriod_Does_Not_Fall_Back_To_The_Latest_Period_For_Out_Of_Range_Dates()
    {
        var smart = new SmartEngineService(_db);

        Assert.Null(await smart.FindPeriodForDateAsync(new(2025, 6, 1)));
        Assert.Equal(0, await smart.EvaluateForDateAsync(new(2025, 6, 1)));

        var inRange = await smart.FindPeriodForDateAsync(new(2026, 11, 15));
        Assert.NotNull(inRange);
        Assert.Equal("Q4 2026", inRange!.PeriodName);
    }

    [Fact]
    public async Task Budget_Evaluation_Only_Counts_Postings_Up_To_The_AsOf_Date()
    {
        var smart = new SmartEngineService(_db);
        var accounts = new ChartOfAccountsService(_db);
        var budgetSvc = new BudgetService(_db, smart);
        var posting = new PostingService(_db, smart);

        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        var ga = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-GA");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        var account = await accounts.CreateAsync(
            "7998", "As-Of Cap Test Account", AccountType.Expense, actor.UserID);
        await budgetSvc.SaveBudgetAsync(
            null, q4.PeriodID, ga.DepartmentID, account.AccountID, 10000m, actor.UserID);

        // A December posting must not leak into a December 1 evaluation.
        await posting.PostEntryAsync(
            new(2026, 12, 20),
            "As-of cap posting",
            actor.UserID,
            new[]
            {
                new JournalLineInput(account.AccountID, ga.DepartmentID, 15000m, 0m),
                new JournalLineInput(cash.AccountID, null, 0m, 15000m)
            });

        _db.SystemAlerts.RemoveRange(await _db.SystemAlerts.ToListAsync());
        await _db.SaveChangesAsync();

        await smart.EvaluateForDateAsync(new(2026, 12, 1));
        Assert.False(await _db.SystemAlerts.AnyAsync(a =>
            a.Message.Contains("As-Of Cap Test Account") && a.Message.Contains("Budget Exceeded")));

        await smart.EvaluateForDateAsync(new(2026, 12, 31));
        Assert.True(await _db.SystemAlerts.AnyAsync(a =>
            a.Message.Contains("As-Of Cap Test Account") && a.Message.Contains("Budget Exceeded")));
    }

    [Fact]
    public async Task Brand_New_Spend_Is_Reported_As_New_Without_A_Percentage_Or_Potential_Saving()
    {
        var smart = new SmartEngineService(_db);
        var accounts = new ChartOfAccountsService(_db);
        var budgetSvc = new BudgetService(_db, smart);
        var posting = new PostingService(_db, smart);

        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        var ga = await _db.Departments.FirstAsync(d => d.DepartmentCode == "DEPT-GA");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");

        // Brand-new expense account with no prior-period spend.
        var account = await accounts.CreateAsync(
            "7997", "Brand New Spend Account", AccountType.Expense, actor.UserID);
        await budgetSvc.SaveBudgetAsync(
            null, q4.PeriodID, ga.DepartmentID, account.AccountID, 5000m, actor.UserID);

        await posting.PostEntryAsync(
            new(2026, 12, 15),
            "Brand new surge posting",
            actor.UserID,
            new[]
            {
                new JournalLineInput(account.AccountID, ga.DepartmentID, 20000m, 0m),
                new JournalLineInput(cash.AccountID, null, 0m, 20000m)
            });

        var alert = await _db.SystemAlerts
            .Where(a => a.Message.Contains("Brand New Spend Account") && a.Message.Contains("Cost Surge"))
            .OrderByDescending(a => a.AlertID)
            .FirstAsync();

        Assert.Contains("(New)", alert.Message);
        Assert.DoesNotContain("100.0%", alert.Message);
        Assert.Contains("\"qoqPct\":null", alert.DetailsAndSuggestions);
        Assert.Contains("\"potentialSaving\":0", alert.DetailsAndSuggestions);
    }

    [Fact]
    public async Task Journal_Draft_Can_Be_Saved_Edited_And_Posted()
    {
        var smart = new SmartEngineService(_db);
        var posting = new PostingService(_db, smart);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var cash = await _db.ChartOfAccounts.FirstAsync(a => a.AccountCode == "1110");
        var revenue = await _db.ChartOfAccounts
            .FirstAsync(a => a.AccountType == AccountType.Revenue && a.Status == RecordStatus.Active);

        // A draft is allowed to be temporarily unbalanced while documents are
        // gathered; only posting enforces the accounting equation.
        var draft = await posting.CreateDraftEntryAsync(
            new(2026, 12, 8), "Draft save regression", actor.UserID,
            new[]
            {
                new JournalLineInput(cash.AccountID, null, 1000m, 0m),
                new JournalLineInput(revenue.AccountID, null, 0m, 800m)
            });

        Assert.Equal(EntryStatus.Draft, draft.Status);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "JOURNAL_ENTRIES"
            && a.EntityID == draft.JournalEntryID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<DomainException>(() =>
            posting.PostDraftEntryAsync(draft.JournalEntryID, actor.UserID));

        var updated = await posting.UpdateDraftEntryAsync(
            draft.JournalEntryID, new(2026, 12, 9), "Draft save regression (balanced)", actor.UserID,
            new[]
            {
                new JournalLineInput(cash.AccountID, null, 1000m, 0m),
                new JournalLineInput(revenue.AccountID, null, 0m, 1000m)
            });

        Assert.Equal(2, updated.Version);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "JOURNAL_ENTRIES"
            && a.EntityID == draft.JournalEntryID.ToString()
            && a.ActionType == AuditActionType.Update));

        var (posted, periodId) = await posting.PostDraftEntryAsync(draft.JournalEntryID, actor.UserID);
        Assert.Equal(EntryStatus.Posted, posted.Status);
        Assert.True(periodId > 0);

        await Assert.ThrowsAsync<DomainException>(() =>
            posting.UpdateDraftEntryAsync(
                draft.JournalEntryID, new(2026, 12, 9), "Should not edit", actor.UserID,
                new[]
                {
                    new JournalLineInput(cash.AccountID, null, 10m, 0m),
                    new JournalLineInput(revenue.AccountID, null, 0m, 10m)
                }));
    }

    [Fact]
    public async Task Sales_Deal_Stage_Changes_Are_Audited_And_Converted_Deals_Lock()
    {
        var rp = new ReceivablesPayablesService(_db, new PostingService(_db));
        var svc = new SalesCrmService(_db, rp);
        var actor = await _db.Users.FirstAsync(u => u.UserName == "accountant");
        var customer = await _db.Customers.FirstAsync(c => c.Status == RecordStatus.Active);

        var deal = await svc.CreateDealAsync(
            customer.CustomerID, "Stage change regression", 50000m, 40,
            new(2026, 12, 20), DealStage.Lead, actor.UserID);

        var moved = await svc.UpdateDealStageAsync(
            deal.DealID, DealStage.Proposal, 65, "Proposal sent to procurement", actor.UserID);

        Assert.Equal(DealStage.Proposal, moved.Stage);
        Assert.Equal(65, moved.WinProbability);
        Assert.Contains("procurement", moved.Notes!);
        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "SALES_DEALS"
            && a.EntityID == deal.DealID.ToString()
            && a.ActionType == AuditActionType.Update));

        await Assert.ThrowsAsync<DomainException>(() =>
            svc.UpdateDealStageAsync(deal.DealID, DealStage.Lead, 120, null, actor.UserID));

        var won = await svc.CreateDealAsync(
            customer.CustomerID, "Converted deal lock", 10000m, 100,
            new(2026, 12, 22), DealStage.Won, actor.UserID);
        var invoice = await svc.ConvertDealToInvoiceAsync(won.DealID, actor.UserID);
        Assert.Equal(DocumentStatus.Draft, invoice.Status);

        var locked = await Assert.ThrowsAsync<DomainException>(() =>
            svc.UpdateDealStageAsync(won.DealID, DealStage.Proposal, 50, null, actor.UserID));
        Assert.Contains("already been converted", locked.Message);
    }

    [Fact]
    public async Task SuperAdmin_Can_Add_Extra_Alert_Thresholds_And_The_Engine_Evaluates_Them()
    {
        var smart = new SmartEngineService(_db);
        var admin = await _db.Users.FirstAsync(u => u.UserName == "superadmin");

        var rule = await smart.CreateAlertRuleAsync(
            "BUDGET_WARNING_EARLY", "Budget Early Warning (65%)", AlertRuleKind.BudgetWarning,
            65m, AlertSeverity.Info, nameof(UserRole.FinanceManager), admin.UserID);

        Assert.True(await _db.AuditLogs.AnyAsync(a =>
            a.EntityName == "ALERT_RULES"
            && a.EntityID == rule.RuleID.ToString()
            && a.ActionType == AuditActionType.Insert));

        await Assert.ThrowsAsync<DomainException>(() => smart.CreateAlertRuleAsync(
            "BUDGET_WARNING_EARLY", "Duplicate", AlertRuleKind.BudgetWarning,
            50m, AlertSeverity.Info, nameof(UserRole.FinanceManager), admin.UserID));

        await Assert.ThrowsAsync<DomainException>(() => smart.CreateAlertRuleAsync(
            "INERT_CUSTOM_RULE", "Inert custom", AlertRuleKind.Custom,
            50m, AlertSeverity.Info, nameof(UserRole.FinanceManager), admin.UserID));

        var updated = await smart.UpdateAlertRuleAsync(
            rule.RuleID, "Budget Early Warning", 60m, AlertSeverity.Warning,
            nameof(UserRole.Accountant), RecordStatus.Active, admin.UserID);
        Assert.Equal(60m, updated.ThresholdValue);
        Assert.Equal(nameof(UserRole.Accountant), updated.TargetRole);

        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        await smart.EvaluateAllAsync(q4.PeriodID, new(2026, 12, 31));

        // The new threshold must produce its own alert even though the seeded
        // 80% warning shares the same metric kind.
        Assert.True(await _db.SystemAlerts.AnyAsync(a => a.RuleID == rule.RuleID));
    }
}