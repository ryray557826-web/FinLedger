using ClosedXML.Excel;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;

namespace FinLedger.Tests;

/// <summary>
/// Coverage for the QuestPDF / ClosedXML exports and the central role/screen
/// access matrix used by both the desktop sidebar and the RenderScreen guard.
/// </summary>
public class ExportAndAccessTests : IDisposable
{
    private readonly string _dir;
    private readonly User _user = new()
    {
        UserID = 1,
        FullName = "Test Accountant",
        UserName = "accountant",
        Role = UserRole.Accountant
    };

    public ExportAndAccessTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "finledger-export-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string PathFor(string name) => Path.Combine(_dir, name);

    private static DashboardSnapshot Snapshot() => new(
        "Q4 2026", "Open", 2, 5, 0, 0, 0, 42, 4, 1, 1,
        1250000m, 450000m, 210000m, 96000m, 48000m, 48000m, 12000m,
        600000m, 490000m, 81.7m, 2.4m, 91.5m,
        new List<DeptCostRow> { new("IT & Cloud Infra", 400000m, 490000m, 22.5m) },
        500000m, 470000m, 0.91, 12000m,
        new List<SurgeDriverDto>
        {
            new(1, "Cloud Host", 240000m, 300000m, 60000m, "+25.0%", 60m, "RecurringVendorSurge",
                new List<string> { "Invoice BILL-2026-0004" })
        },
        0, 0m, 3, 0, true,
        new List<ChartPoint>(),
        new List<ChartPoint>(),
        new List<ChartPoint>(),
        new List<FiscalPeriod>(),
        new List<AlertRule>(),
        new List<AuditPreviewRow>(),
        new List<JournalPreviewRow>(),
        new List<ExpenseClaim>(),
        new List<SystemAlert>());

    [Fact]
    public void ExportToPdf_Writes_A_Valid_Pdf_Stream()
    {
        var path = PathFor("report.pdf");
        ExportService.ExportToPdf(
            path, "Trial Balance", _user,
            new[] { "Account", "Debit", "Credit" },
            new List<string[]> { new[] { "1110 Cash", "1000.00", "0.00" } });

        Assert.True(File.Exists(path));
        var header = new byte[5];
        using (var fs = File.OpenRead(path)) fs.Read(header, 0, header.Length);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(header));
    }

    [Fact]
    public void ExportToExcel_Writes_Report_Sheet_With_Headers_And_Numeric_Values()
    {
        var path = PathFor("report.xlsx");
        ExportService.ExportToExcel(
            path, "Trial Balance", _user,
            new[] { "Account", "Debit", "Credit" },
            new List<string[]> { new[] { "1110 Cash", "1,000.00", "0.00" } });

        using var wb = new XLWorkbook(path);
        var ws = wb.Worksheet("Report");
        Assert.Equal("Account", ws.Cell(4, 1).GetString());
        Assert.Equal("Debit", ws.Cell(4, 2).GetString());
        Assert.Equal(1000d, ws.Cell(5, 2).GetDouble());
        Assert.Equal(0d, ws.Cell(5, 3).GetDouble());
        Assert.Contains("Trial Balance", ws.Cell(2, 1).GetString());
    }

    [Fact]
    public void Owner_Summary_Exports_Produce_Both_Formats()
    {
        var pdf = PathFor("owner.pdf");
        var xlsx = PathFor("owner.xlsx");
        var snapshot = Snapshot();

        ExportService.ExportOwnerSummaryPdf(pdf, _user, snapshot);
        ExportService.ExportOwnerSummaryExcel(xlsx, _user, snapshot);

        Assert.True(new FileInfo(pdf).Length > 0);
        Assert.True(new FileInfo(xlsx).Length > 0);

        var header = new byte[5];
        using (var fs = File.OpenRead(pdf)) fs.Read(header, 0, header.Length);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(header));

        using var wb = new XLWorkbook(xlsx);
        var ws = wb.Worksheet("Report");
        Assert.Equal("Business Area", ws.Cell(4, 1).GetString());
        Assert.Equal("8. Accounting Integrity", ws.Cell(12, 1).GetString());
        Assert.Contains("Q4 2026", ws.Cell(2, 1).GetString());
    }

    [Theory]
    [InlineData(UserRole.SuperAdmin, "Users & Roles", true)]
    [InlineData(UserRole.SuperAdmin, "Journal Entries", false)]
    [InlineData(UserRole.Accountant, "Journal Entries", true)]
    [InlineData(UserRole.Accountant, "Approval Queue", false)]
    [InlineData(UserRole.FinanceManager, "Smart Alerts", true)]
    [InlineData(UserRole.FinanceManager, "Journal Entries", false)]
    [InlineData(UserRole.OfficeClerk, "New Expense Claim", true)]
    [InlineData(UserRole.OfficeClerk, "Audit Trail", false)]
    [InlineData(UserRole.Auditor, "Audit Trail", true)]
    [InlineData(UserRole.Auditor, "Journal Entries", true)]
    [InlineData(UserRole.Auditor, "Invoices (AR)", true)]
    [InlineData(UserRole.Auditor, "Vendor Bills (AP)", true)]
    [InlineData(UserRole.Auditor, "Cloud Sync & Comparison", false)]
    public void CanAccess_Matches_The_Role_Screen_Matrix(UserRole role, string screen, bool expected)
    {
        Assert.Equal(expected, ScreenAccessPolicy.CanAccess(role, screen));
    }

    [Fact]
    public void Every_Role_Can_Open_Its_Dashboard_And_Unknown_Screens_Are_Denied()
    {
        foreach (var role in Enum.GetValues<UserRole>())
        {
            Assert.True(ScreenAccessPolicy.CanAccess(role, "Dashboard"));
            Assert.False(ScreenAccessPolicy.CanAccess(role, "Not A Real Screen"));
            Assert.False(ScreenAccessPolicy.CanAccess(role, " "));
        }
    }
}
