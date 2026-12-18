using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class ReportingService
{
    private readonly IFinLedgerDbContext _db;
    public ReportingService(IFinLedgerDbContext db) => _db = db;

    public async Task<List<TrialBalanceRow>> GetTrialBalanceAsync(DateOnly? asOfDate = null)
    {
        var query = _db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted);
        if (asOfDate.HasValue) query = query.Where(l => l.JournalEntry.PostingDate <= asOfDate.Value);

        var grouped = await query
            .GroupBy(l => new { l.AccountID, l.Account.AccountCode, l.Account.AccountName, l.Account.AccountType })
            .Select(g => new { g.Key.AccountID, g.Key.AccountCode, g.Key.AccountName, g.Key.AccountType, Dr = g.Sum(x => x.Debit), Cr = g.Sum(x => x.Credit) })
            .OrderBy(x => x.AccountCode)
            .ToListAsync();

        return grouped.Select(x =>
        {
            decimal normal = x.AccountType is AccountType.Asset or AccountType.Expense ? x.Dr - x.Cr : x.Cr - x.Dr;
            return new TrialBalanceRow(x.AccountID, x.AccountCode, x.AccountName, x.AccountType, x.Dr, x.Cr, normal, normal < 0);
        }).ToList();
    }

    public async Task<IncomeStatementReport> GetIncomeStatementAsync(DateOnly start, DateOnly end)
    {
        var rows = await _db.JournalLines
            .Where(l => l.JournalEntry.Status == EntryStatus.Posted
                && l.JournalEntry.PostingDate >= start && l.JournalEntry.PostingDate <= end
                && (l.Account.AccountType == AccountType.Revenue || l.Account.AccountType == AccountType.Expense))
            .GroupBy(l => new { l.Account.AccountCode, l.Account.AccountName, l.Account.AccountType })
            .Select(g => new { g.Key.AccountCode, g.Key.AccountName, g.Key.AccountType, Dr = g.Sum(x => x.Debit), Cr = g.Sum(x => x.Credit) })
            .OrderBy(x => x.AccountCode)
            .ToListAsync();

        var revs = rows.Where(r => r.AccountType == AccountType.Revenue)
            .Select(r => new StatementLineRow(r.AccountCode, r.AccountName, r.AccountType, r.Cr - r.Dr)).ToList();
        var exps = rows.Where(r => r.AccountType == AccountType.Expense)
            .Select(r => new StatementLineRow(r.AccountCode, r.AccountName, r.AccountType, r.Dr - r.Cr)).ToList();

        var totRev = revs.Sum(r => r.Amount);
        var totExp = exps.Sum(e => e.Amount);
        return new IncomeStatementReport(start, end, revs, exps, totRev, totExp, totRev - totExp);
    }

    public async Task<BalanceSheetReport> GetBalanceSheetAsync(DateOnly asOf)
    {
        var tb = await GetTrialBalanceAsync(asOf);
        var assets = tb.Where(r => r.AccountType == AccountType.Asset)
            .Select(r => new StatementLineRow(r.AccountCode, r.AccountName, r.AccountType, r.NormalBalance)).ToList();
        var liabs = tb.Where(r => r.AccountType == AccountType.Liability)
            .Select(r => new StatementLineRow(r.AccountCode, r.AccountName, r.AccountType, r.NormalBalance)).ToList();
        var equity = tb.Where(r => r.AccountType == AccountType.Equity)
            .Select(r => new StatementLineRow(r.AccountCode, r.AccountName, r.AccountType, r.NormalBalance)).ToList();

        var netIncome = tb.Where(r => r.AccountType == AccountType.Revenue).Sum(r => r.NormalBalance)
                      - tb.Where(r => r.AccountType == AccountType.Expense).Sum(r => r.NormalBalance);

        if (netIncome != 0)
            equity.Add(new StatementLineRow("3999", "Current Period Net Income", AccountType.Equity, netIncome));

        // PFRS / PAS 1 current vs non-current presentation.
        var currentAssetCodes = new HashSet<string>(StringComparer.Ordinal) { "1110", "1120", "1130" };
        var currentLiabilityCodes = new HashSet<string>(StringComparer.Ordinal) { "2110", "2120", "2130", "2140" };

        var currentAssets = assets
            .Where(a => currentAssetCodes.Contains(a.AccountCode) || a.AccountCode.StartsWith("11", StringComparison.Ordinal))
            .ToList();
        var nonCurrentAssets = assets.Except(currentAssets).ToList();
        var currentLiabilities = liabs
            .Where(l => currentLiabilityCodes.Contains(l.AccountCode) || l.AccountCode.StartsWith("21", StringComparison.Ordinal))
            .ToList();
        var nonCurrentLiabilities = liabs.Except(currentLiabilities).ToList();

        return new BalanceSheetReport(asOf, assets, liabs, equity,
            assets.Sum(a => a.Amount), liabs.Sum(l => l.Amount), equity.Sum(e => e.Amount))
        {
            CurrentAssets = currentAssets,
            NonCurrentAssets = nonCurrentAssets,
            CurrentLiabilities = currentLiabilities,
            NonCurrentLiabilities = nonCurrentLiabilities
        };
    }

    /// <summary>
    /// Builds a BIR Form 2307 / 1601-EQ ready withholding schedule for one
    /// vendor and fiscal period. Each seeded withholding code is mapped to its
    /// official BIR alphanumeric tax code (ATC).
    /// </summary>
    public async Task<Bir2307Summary> GetBir2307SummaryAsync(int vendorId, int periodId)
    {
        var period = await _db.FiscalPeriods.FirstAsync(p => p.PeriodID == periodId);
        var vendor = await _db.Vendors.FirstAsync(v => v.VendorID == vendorId);

        var bills = await _db.Bills
            .Include(b => b.WithholdingTax)
            .Include(b => b.Lines)
            .Where(b => b.VendorID == vendorId
                && b.Status == DocumentStatus.Posted
                && b.WithholdingTaxID != null
                && b.BillDate >= period.StartDate
                && b.BillDate <= period.EndDate)
            .ToListAsync();

        var lines = new List<Bir2307Line>();
        decimal totalIncome = 0, totalTax = 0;
        foreach (var group in bills.GroupBy(b => b.WithholdingTax!))
        {
            var income = group.Sum(b => b.Lines.Sum(l => Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero)));
            var withheld = group.Sum(b => Math.Round(
                b.Lines.Sum(l => Math.Round(l.Amount, 2, MidpointRounding.AwayFromZero))
                * (b.WithholdingTax!.Rate / 100m), 2, MidpointRounding.AwayFromZero));

            totalIncome += income;
            totalTax += withheld;
            lines.Add(new Bir2307Line(
                group.Key.Code,
                BirCompliance.AtcFor(group.Key.Code) ?? group.Key.Code,
                income,
                group.Key.Rate,
                withheld));
        }

        return new Bir2307Summary(
            BirCompliance.CompanyTin,
            BirCompliance.CompanyRegisteredName,
            BirCompliance.CompanyAddress,
            vendor.TaxID ?? string.Empty,
            vendor.VendorName,
            vendor.Address ?? string.Empty,
            period.PeriodName,
            totalIncome,
            totalTax,
            lines.OrderBy(l => l.ATC, StringComparer.Ordinal).ToList());
    }

    public async Task<List<AgingRow>> GetArAgingAsync(DateOnly asOf)
    {
        var invoices = await _db.Invoices
            .Include(i => i.Customer)
            .Include(i => i.Lines).ThenInclude(l => l.TaxCode)
            .Include(i => i.Payments).ThenInclude(p => p.JournalEntry)
            .Where(i => i.Status == DocumentStatus.Posted)
            .OrderBy(i => i.DueDate)
            .ToListAsync();

        var result = new List<AgingRow>();
        foreach (var inv in invoices)
        {
            var totalDue = inv.Lines.Sum(l =>
            {
                var net = Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero);
                return net + Math.Round(net * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero);
            });
            var paid = inv.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var rem = totalDue - paid;
            if (rem <= 0) continue;

            var days = Math.Max(0, asOf.DayNumber - inv.DueDate.DayNumber);
            var bucket = days == 0 ? "Current" : days <= 30 ? "1-30" : days <= 60 ? "31-60" : days <= 90 ? "61-90" : "Over 90";
            var state = paid == 0 ? "Unpaid" : "Partially Paid";
            result.Add(new AgingRow(inv.InvoiceID, inv.InvoiceNumber, inv.Customer.CustomerName, inv.IssueDate, inv.DueDate, totalDue, paid, rem, state, days, bucket));
        }
        return result;
    }

    public async Task<List<AgingRow>> GetApAgingAsync(DateOnly asOf)
    {
        var bills = await _db.Bills
            .Include(b => b.Vendor)
            .Include(b => b.WithholdingTax)
            .Include(b => b.Lines).ThenInclude(l => l.TaxCode)
            .Include(b => b.Payments).ThenInclude(p => p.JournalEntry)
            .Where(b => b.Status == DocumentStatus.Posted)
            .OrderBy(b => b.DueDate)
            .ToListAsync();

        var result = new List<AgingRow>();
        foreach (var bill in bills)
        {
            var netSub = bill.Lines.Sum(l => l.Amount);
            var vat = bill.Lines.Sum(l => Math.Round(l.Amount * (l.TaxCode.Rate / 100m), 2, MidpointRounding.AwayFromZero));
            var wt = bill.WithholdingTax is not null ? Math.Round(netSub * (bill.WithholdingTax.Rate / 100m), 2, MidpointRounding.AwayFromZero) : 0m;
            var netPayable = netSub + vat - wt;
            var paid = bill.Payments.Where(p => p.JournalEntry?.Status == EntryStatus.Posted).Sum(p => p.Amount);
            var rem = netPayable - paid;
            if (rem <= 0) continue;

            var days = Math.Max(0, asOf.DayNumber - bill.DueDate.DayNumber);
            var bucket = days == 0 ? "Current" : days <= 30 ? "1-30" : days <= 60 ? "31-60" : days <= 90 ? "61-90" : "Over 90";
            var state = paid == 0 ? "Unpaid" : "Partially Paid";
            result.Add(new AgingRow(bill.BillID, bill.BillNumber, bill.Vendor.VendorName, bill.BillDate, bill.DueDate, netPayable, paid, rem, state, days, bucket));
        }
        return result;
    }

    public async Task<TaxSummaryReport> GetTaxSummaryAsync(int periodId)
    {
        var period = await _db.FiscalPeriods.FirstAsync(p => p.PeriodID == periodId);

        var invoices = await _db.Invoices.Include(i => i.Lines).ThenInclude(l => l.TaxCode)
            .Where(i => i.Status == DocumentStatus.Posted && i.IssueDate >= period.StartDate && i.IssueDate <= period.EndDate).ToListAsync();

        var bills = await _db.Bills.Include(b => b.WithholdingTax).Include(b => b.Lines).ThenInclude(l => l.TaxCode)
            .Where(b => b.Status == DocumentStatus.Posted && b.BillDate >= period.StartDate && b.BillDate <= period.EndDate).ToListAsync();

        decimal outputVat = invoices.SelectMany(i => i.Lines).Where(l => l.TaxCode.TaxType == TaxType.OutputVAT)
            .Sum(l => Math.Round(Math.Round(l.Quantity * l.UnitPrice, 2) * (l.TaxCode.Rate / 100m), 2));

        decimal inputVat = bills.SelectMany(b => b.Lines).Where(l => l.TaxCode.TaxType == TaxType.InputVAT)
            .Sum(l => Math.Round(l.Amount * (l.TaxCode.Rate / 100m), 2));

        var wtByCode = bills.Where(b => b.WithholdingTax != null)
            .GroupBy(b => b.WithholdingTax!.Code)
            .ToDictionary(g => g.Key, g => g.Sum(b => Math.Round(b.Lines.Sum(l => l.Amount) * (b.WithholdingTax!.Rate / 100m), 2)));

        return new TaxSummaryReport(period.PeriodName, outputVat, inputVat, outputVat - inputVat, wtByCode);
    }
}
