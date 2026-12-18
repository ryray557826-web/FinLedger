using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Tests;

public class ReportingAndSecurityTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly FinLedgerDbContext _db;

    public ReportingAndSecurityTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var opts = new DbContextOptionsBuilder<FinLedgerDbContext>().UseSqlite(_conn).Options;
        _db = new FinLedgerDbContext(opts);
        DbSeeder.SeedAsync(_db).GetAwaiter().GetResult();
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public async Task Auth_Locks_After_Five_Failed_Logins_And_EnforceAccess_Audits_Auditor_Write()
    {
        var auth = new AuthService(_db);
        for (int i = 0; i < 4; i++)
            await Assert.ThrowsAsync<DomainException>(() => auth.LoginAsync("accountant", "badpass"));

        var locked = await Assert.ThrowsAsync<DomainException>(() => auth.LoginAsync("accountant", "badpass"));
        Assert.Contains("locked", locked.Message, StringComparison.OrdinalIgnoreCase);

        var auditor = await auth.LoginAsync("auditor", "password");
        await Assert.ThrowsAsync<DomainException>(() => auth.EnforceAccessAsync(auditor, true, UserRole.Accountant));
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.UserID == auditor.UserID && a.ActionType == AuditActionType.UnauthorizedWrite));
    }

    [Fact]
    public async Task ReportingService_Generates_Balanced_Statements_And_Aging_And_TaxSummary()
    {
        var rpt = new ReportingService(_db);
        var inc = await rpt.GetIncomeStatementAsync(new(2026, 1, 1), new(2026, 12, 31));
        Assert.True(inc.TotalExpense > 0);

        var bs = await rpt.GetBalanceSheetAsync(new(2026, 12, 31));
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilities + bs.TotalEquityWithNetIncome);

        var ap = await rpt.GetApAgingAsync(new(2026, 12, 6));
        Assert.NotEmpty(ap);

        var q4 = await _db.FiscalPeriods.FirstAsync(p => p.PeriodName == "Q4 2026");
        var tax = await rpt.GetTaxSummaryAsync(q4.PeriodID);
        Assert.Equal(q4.PeriodName, tax.PeriodName);
    }

    [Fact]
    public async Task SmartEngine_DismissAlert_Updates_Status_And_Writes_AuditLog()
    {
        var fm = await _db.Users.FirstAsync(u => u.UserName == "finmanager");
        var alert = await _db.SystemAlerts.FirstAsync(a => a.UserID == fm.UserID && a.IsDismissed == "No");

        await new SmartEngineService(_db).DismissAlertAsync(alert.AlertID, fm.UserID);

        var reloaded = await _db.SystemAlerts.FirstAsync(a => a.AlertID == alert.AlertID);
        Assert.Equal("Yes", reloaded.IsDismissed);
        Assert.True(await _db.AuditLogs.AnyAsync(a => a.EntityName == "SYSTEM_ALERTS" && a.EntityID == alert.AlertID.ToString()));
    }
}
