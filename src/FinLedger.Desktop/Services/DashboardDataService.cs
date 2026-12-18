using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Services;

public record DeptCostRow(string DeptName, decimal Prior, decimal Current, decimal VariancePct);
public record ChartPoint(string Label, decimal Value1, decimal Value2 = 0m);
public record AuditPreviewRow(int LogID, string Time, string User, string Entity, string Action);
public record JournalPreviewRow(string EntryNo, string Date, string Description, decimal Amount, string Status);

public record DashboardSnapshot(
    string CurrentPeriodName,
    string CurrentPeriodStatus,
    int UnreadAlertCount,
    int ActiveUsers,
    int LockedAccounts,
    int UsersWithFailedLogins,
    int UnauthorizedWriteAttempts,
    int TotalAuditLogs,
    int ActiveAlertRules,
    int DraftDocs,
    int PendingApprovalClaims,
    decimal CashBalance,
    decimal ReceivablesBalance,
    decimal PayablesBalance,
    decimal OutputVat,
    decimal InputVat,
    decimal NetVatPosition,
    decimal WithholdingTotal,
    decimal QuarterBudget,
    decimal QuarterActualSpend,
    decimal BudgetUtilizationPct,
    decimal CurrentRatio,
    decimal OperatingEfficiencyPct,
    List<DeptCostRow> DeptVarianceRows,
    decimal ProjectedNextQuarterSpend,
    decimal NextQuarterBudgetCap,
    double? ProjectionRSquared,
    decimal TopSurgeSaving,
    List<SurgeDriverDto> TopSurgeDrivers,
    int ClerkOpenClaims,
    decimal ClerkPendingTotal,
    int AuditEventsToday,
    int ReversalCount,
    bool TrialBalanceBalanced,
    List<ChartPoint> QuarterlyRevVsExp,
    List<ChartPoint> AuditByActionChart,
    List<ChartPoint> AgingExposureChart,
    List<FiscalPeriod> FiscalPeriods,
    List<AlertRule> AlertRules,
    List<AuditPreviewRow> RecentAudits,
    List<JournalPreviewRow> RecentJournals,
    List<ExpenseClaim> ClerkClaims,
    List<SystemAlert> UserAlerts
);

public class DashboardDataService
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    public DashboardDataService(Func<FinLedgerDbContext> dbFactory) => _dbFactory = dbFactory;

    public async Task<DashboardSnapshot> LoadAsync(int userId)
    {
        await using var db = _dbFactory();
        var periods = await db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
        var curr = FiscalPeriodSelection.Current(periods)
            ?? throw new InvalidOperationException("No fiscal periods are configured.");
        var prev = FiscalPeriodSelection.Previous(periods, curr);
        var next = FiscalPeriodSelection.Next(periods, curr);

        var userAlerts = await db.SystemAlerts.Include(a => a.Rule)
            .Where(a => a.UserID == userId && a.IsDismissed == "No")
            .OrderByDescending(a => a.AlertID).ToListAsync();

        var activeUsers = await db.Users.CountAsync(u => u.Status == RecordStatus.Active);
        var lockedUsers = await db.Users.CountAsync(u => u.LockedUntil != null && u.LockedUntil > DateTime.UtcNow);
        var failedUsers = await db.Users.CountAsync(u => u.FailedAttempts > 0);
        var unauthWrites = await db.AuditLogs.CountAsync(a => a.ActionType == AuditActionType.UnauthorizedWrite);
        var auditCount = await db.AuditLogs.CountAsync();
        var alertRules = await db.AlertRules.OrderBy(r => r.RuleID).ToListAsync();
        var drafts = await db.JournalEntries.CountAsync(j => j.Status == EntryStatus.Draft)
                   + await db.Invoices.CountAsync(i => i.Status == DocumentStatus.Draft)
                   + await db.Bills.CountAsync(b => b.Status == DocumentStatus.Draft);
        var pendingClaims = await db.ExpenseClaims.CountAsync(c => c.Status == ClaimStatus.Submitted);

        var rpt = new ReportingService(db);
        var tb = await rpt.GetTrialBalanceAsync();
        bool tbBalanced = tb.Sum(x => x.TotalDebit) == tb.Sum(x => x.TotalCredit);

        decimal Bal(string code) => tb.FirstOrDefault(x => x.AccountCode == code)?.NormalBalance ?? 0m;
        var cash = Bal("1110"); var ar = Bal("1120"); var ap = Bal("2110");

        var totalAssets = tb.Where(x => x.AccountType == AccountType.Asset).Sum(x => x.NormalBalance);
        var totalLiabs = tb.Where(x => x.AccountType == AccountType.Liability).Sum(x => x.NormalBalance);
        var currentRatio = totalLiabs > 0 ? Math.Round(totalAssets / totalLiabs, 2) : totalAssets > 0 ? 9.99m : 0m;
        var totalRev = tb.Where(x => x.AccountType == AccountType.Revenue).Sum(x => x.NormalBalance);
        var totalExp = tb.Where(x => x.AccountType == AccountType.Expense).Sum(x => x.NormalBalance);
        var opEff = totalRev > 0 ? Math.Round((totalRev - totalExp) / totalRev * 100m, 1) : 0m;

        var taxSummary = await rpt.GetTaxSummaryAsync(curr.PeriodID);
        var wtTotal = taxSummary.WithholdingByCode.Values.Sum();

        var qBudget = await db.Budgets.Where(b => b.PeriodID == curr.PeriodID).SumAsync(b => b.BudgetAmount);
        var qActual = await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted
            && l.Account.AccountType == AccountType.Expense
            && l.JournalEntry.PostingDate >= curr.StartDate && l.JournalEntry.PostingDate <= curr.EndDate)
            .SumAsync(l => l.Debit - l.Credit);
        var budUtil = qBudget > 0 ? Math.Round(qActual / qBudget * 100m, 1) : 0m;

        var depts = await db.Departments.OrderBy(d => d.DepartmentName).ToListAsync();
        var rows = new List<DeptCostRow>();
        foreach (var d in depts)
        {
            var cCost = await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.DepartmentID == d.DepartmentID
                && l.Account.AccountType == AccountType.Expense
                && l.JournalEntry.PostingDate >= curr.StartDate && l.JournalEntry.PostingDate <= curr.EndDate)
                .SumAsync(l => l.Debit - l.Credit);
            var pCost = prev is null ? 0m : await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.DepartmentID == d.DepartmentID
                && l.Account.AccountType == AccountType.Expense
                && l.JournalEntry.PostingDate >= prev.StartDate && l.JournalEntry.PostingDate <= prev.EndDate)
                .SumAsync(l => l.Debit - l.Credit);
            var pct = pCost == 0 ? (cCost > 0 ? 100m : 0m) : Math.Round((cCost - pCost) / pCost * 100m, 1);
            rows.Add(new DeptCostRow(d.DepartmentName, pCost, cCost, pct));
        }

        var smart = new SmartEngineService(db);
        decimal proj = 0m, cap = 0m, surgeSaving = 0m;
        double? r2 = null;
        List<SurgeDriverDto> surgeDrivers = new();

        var it = depts.FirstOrDefault(d => d.DepartmentCode == "DEPT-IT");
        var soft = await db.ChartOfAccounts.FirstOrDefaultAsync(a => a.AccountCode == "6120");
        if (it is not null && soft is not null)
        {
            var (top5, saving, _) = await smart.RankTopCostDriversAsync(soft.AccountID, it.DepartmentID, curr, prev);
            surgeDrivers = top5; surgeSaving = saving;
        }

        if (next is not null && it is not null)
        {
            var host = await db.ChartOfAccounts.FirstOrDefaultAsync(a => a.AccountCode == "6130");
            if (host is not null)
            {
                var hist = periods.Where(p => p.StartDate < next.StartDate).TakeLast(4).ToList();
                var series = new List<decimal>();
                foreach (var hp in hist) series.Add(await smart.GetActualSpendAsync(host.AccountID, it.DepartmentID, hp.StartDate, hp.EndDate));
                var reg = SmartEngineService.ComputeLinearRegression(series);
                proj = reg.Projection; r2 = reg.RSquared;
                cap = await db.Budgets.Where(b => b.PeriodID == next.PeriodID && b.AccountID == host.AccountID && b.DepartmentID == it.DepartmentID)
                    .Select(b => b.BudgetAmount).FirstOrDefaultAsync();
            }
        }

        var qRevExp = new List<ChartPoint>();
        foreach (var fp in FiscalPeriodSelection.Recent(periods, 4, curr))
        {
            var rev = await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.Account.AccountType == AccountType.Revenue
                && l.JournalEntry.PostingDate >= fp.StartDate && l.JournalEntry.PostingDate <= fp.EndDate).SumAsync(l => l.Credit - l.Debit);
            var exp = await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.Account.AccountType == AccountType.Expense
                && l.JournalEntry.PostingDate >= fp.StartDate && l.JournalEntry.PostingDate <= fp.EndDate).SumAsync(l => l.Debit - l.Credit);
            qRevExp.Add(new ChartPoint(fp.PeriodName, rev, exp));
        }

        var auditChart = await db.AuditLogs.GroupBy(a => a.ActionType).Select(g => new ChartPoint(g.Key.ToString(), g.Count(), 0m)).ToListAsync();
        var recentAudits = await db.AuditLogs.Include(a => a.User).OrderByDescending(a => a.LogID).Take(8)
            .Select(a => new AuditPreviewRow(a.LogID, a.DateRecorded.ToString("MM-dd HH:mm"), a.User.UserName, a.EntityName, a.ActionType.ToString())).ToListAsync();

        var recentJournals = await db.JournalEntries.Include(j => j.Lines).OrderByDescending(j => j.JournalEntryID).Take(6)
            .Select(j => new JournalPreviewRow(j.EntryNumber, j.PostingDate.ToString("yyyy-MM-dd"), j.Description, j.Lines.Sum(l => l.Debit), j.Status.ToString())).ToListAsync();

        var asOfDate = DateOnly.FromDateTime(DateTime.Today);
        var arAging = await rpt.GetArAgingAsync(asOfDate);
        var apAging = await rpt.GetApAgingAsync(asOfDate);
        var agingChart = new[] { "Current", "1-30", "31-60", "61-90", "Over 90" }.Select(b => new ChartPoint(
            b, arAging.Where(x => x.Bucket == b).Sum(x => x.RemainingBalance), apAging.Where(x => x.Bucket == b).Sum(x => x.RemainingBalance))).ToList();

        var claims = await db.ExpenseClaims.Include(c => c.Lines).Where(c => c.UserID == userId).OrderByDescending(c => c.ClaimID).ToListAsync();
        var openClaims = claims.Where(c => c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted).ToList();

        var today = DateTime.UtcNow.Date;
        var auditsToday = await db.AuditLogs.CountAsync(a => a.DateRecorded >= today);
        var reversals = await db.JournalEntries.CountAsync(j => j.ReversesEntryID != null && j.Status == EntryStatus.Posted);

        return new DashboardSnapshot(
            curr.PeriodName, curr.Status.ToString(), userAlerts.Count,
            activeUsers, lockedUsers, failedUsers, unauthWrites, auditCount, alertRules.Count(r => r.Status == RecordStatus.Active),
            drafts, pendingClaims, cash, ar, ap, taxSummary.OutputVAT, taxSummary.InputVAT, taxSummary.NetVATPayable, wtTotal,
            qBudget, qActual, budUtil, currentRatio, opEff, rows, proj, cap, r2, surgeSaving, surgeDrivers,
            openClaims.Count, openClaims.SelectMany(c => c.Lines).Sum(l => l.Amount),
            auditsToday, reversals, tbBalanced, qRevExp, auditChart, agingChart, periods, alertRules, recentAudits, recentJournals, claims, userAlerts);
    }

    public async Task SaveThemeAsync(int userId, string theme)
    {
        await using var db = _dbFactory();
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserID == userId);
        if (user is not null) { user.ThemePreference = theme; await db.SaveChangesAsync(); }
    }
}

