using System.Drawing;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

public class FinancialStatementsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly SegmentedTabsControl _tabs;
    private readonly DataGridView _grid;
    private readonly Label _lblFooter;
    private readonly Label _k1, _k2, _k3;
    private readonly MultiBarChartControl _chart;

    public FinancialStatementsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 185f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Top 3 KPI Summary Cards
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 3; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));

        (RoundedPanel Card, Label Val) MakeKpi(string title, VectorIconKind icon, Color tint)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = tint; c.Margin = new Padding(0, 0, 10, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(16, 20), IconKind = icon, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(title, p, 8f, true, p.TextSecondary); l1.Location = new Point(66, 18);
            var l2 = UiFactory.Label("₱0.00", p, 15f, true); l2.Location = new Point(66, 38);
            c.Controls.AddRange(new Control[] { l1, l2 });
            return (c, l2);
        }
        var c1 = MakeKpi("TOTAL DEBITS / ASSETS", VectorIconKind.Scale, Theme.ElectricBlue); _k1 = c1.Val;
        var c2 = MakeKpi("TOTAL CREDITS / LIAB + EQ", VectorIconKind.Book, Theme.StatusSuccess); _k2 = c2.Val;
        var c3 = MakeKpi("NET INCOME / INTEGRITY", VectorIconKind.TrendUp, Theme.StatusWarning); _k3 = c3.Val; c3.Card.Margin = new Padding(0);
        kpiRow.Controls.Add(c1.Card, 0, 0); kpiRow.Controls.Add(c2.Card, 1, 0); kpiRow.Controls.Add(c3.Card, 2, 0);

        // Middle Visual Chart Card
        var chartCard = UiFactory.Card(p); chartCard.Dock = DockStyle.Fill; chartCard.Margin = new Padding(0, 0, 0, 10); chartCard.Padding = new Padding(16, 38, 16, 10);
        var cl = UiFactory.Label("FINANCIAL STATEMENT COMPOSITION", p, 8.5f, true, p.TextSecondary); cl.Location = new Point(16, 12);
        chartCard.Controls.Add(cl);
        _chart = new MultiBarChartControl { Dock = DockStyle.Fill, Color1 = Theme.ElectricBlue, Color2 = Theme.StatusSuccess, Legend1 = "Debit / Asset", Legend2 = "Credit / Liab", TextColor = p.TextSecondary, GridColor = p.Border };
        chartCard.Controls.Add(_chart);

        // Bottom Toolbar (Modern Segmented Tabs!) + Table Card
        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 2, 0, 0) };
        _tabs = new SegmentedTabsControl(p, ("Trial Balance", VectorIconKind.Scale), ("Income Statement", VectorIconKind.TrendUp), ("Balance Sheet", VectorIconKind.Chart));
        _tabs.Width = 510; _tabs.Margin = new Padding(0, 2, 12, 0);
        _tabs.SelectedIndexChanged += async (_, _) => await LoadAsync();
        var btnPdf = UiFactory.OutlineButton("Export PDF", p, 110);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 110);
        bar.Controls.AddRange(new Control[] { _tabs, btnPdf, btnXls });

        _grid = UiFactory.Grid(p);
        _lblFooter = UiFactory.Label("", p, 9.5f, true, Theme.BrandLightBlue); _lblFooter.Dock = DockStyle.Bottom; _lblFooter.Height = 28;
        var tblCard = UiFactory.WrapInTableCard(p, "Financial Statements (Live FinLedgerDB)", VectorIconKind.Chart, bar, _grid);
        tblCard.Controls.Add(_lblFooter);

        btnPdf.Click += (_, _) => Export(true);
        btnXls.Click += (_, _) => Export(false);

        root.Controls.Add(kpiRow, 0, 0); root.Controls.Add(chartCard, 0, 1); root.Controls.Add(tblCard, 0, 2);
        Controls.Add(root);
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var rpt = new ReportingService(db);
        _grid.Columns.Clear(); _grid.Rows.Clear();

        if (_tabs.SelectedIndex == 0)
        {
            _grid.Columns.Add("Code", "Code"); _grid.Columns.Add("Name", "Account"); _grid.Columns.Add("Type", "Type");
            _grid.Columns.Add("Dr", "Debit"); _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns.Add("Cr", "Credit"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns.Add("Bal", "Normal Balance"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            UiFactory.EnableStatusPills(_grid, 2);

            var tb = await rpt.GetTrialBalanceAsync();
            foreach (var r in tb) _grid.Rows.Add(r.AccountCode, r.AccountName, r.AccountType.ToString(), r.TotalDebit.ToString("N2"), r.TotalCredit.ToString("N2"), r.NormalBalance.ToString("N2") + (r.IsAbnormal ? " (Abnormal)" : ""));
            var dr = tb.Sum(x => x.TotalDebit); var cr = tb.Sum(x => x.TotalCredit);
            _k1.Text = $"₱{dr:N2}"; _k2.Text = $"₱{cr:N2}"; _k3.Text = dr == cr ? "BALANCED ✓" : "OUT OF BALANCE";
            _lblFooter.Text = $"Total Debit: ₱{dr:N2}   |   Total Credit: ₱{cr:N2}   |   {_k3.Text}";
            _chart.Legend1 = "Debit"; _chart.Legend2 = "Credit";
            _chart.Items = tb.Take(7).Select(x => new MultiBarChartControl.BarSeriesItem(x.AccountCode, x.TotalDebit, x.TotalCredit)).ToList();
        }
        else if (_tabs.SelectedIndex == 1)
        {
            _grid.Columns.Add("Cat", "Section"); _grid.Columns.Add("Code", "Code"); _grid.Columns.Add("Name", "Account");
            _grid.Columns.Add("Amt", "Amount"); _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            UiFactory.EnableStatusPills(_grid, 0);

            var inc = await rpt.GetIncomeStatementAsync(new(DateTime.Today.Year, 1, 1), new(DateTime.Today.Year, 12, 31));
            foreach (var r in inc.Revenues) _grid.Rows.Add("Revenue", r.AccountCode, r.AccountName, r.Amount.ToString("N2"));
            foreach (var e in inc.Expenses) _grid.Rows.Add("Expense", e.AccountCode, e.AccountName, e.Amount.ToString("N2"));
            _k1.Text = $"₱{inc.TotalRevenue:N2}"; _k2.Text = $"₱{inc.TotalExpense:N2}"; _k3.Text = $"₱{inc.NetIncome:N2}";
            _lblFooter.Text = $"Total Revenue: ₱{inc.TotalRevenue:N2}   |   Total Expense: ₱{inc.TotalExpense:N2}   |   Net Income: ₱{inc.NetIncome:N2}";
            _chart.Legend1 = "Amount"; _chart.Legend2 = null; _chart.Color2 = null;
            _chart.Items = inc.Revenues.Concat(inc.Expenses).Select(x => new MultiBarChartControl.BarSeriesItem(x.AccountCode, x.Amount)).ToList();
        }
        else
        {
            _grid.Columns.Add("Cat", "Section"); _grid.Columns.Add("Code", "Code"); _grid.Columns.Add("Name", "Account");
            _grid.Columns.Add("Amt", "Balance"); _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            UiFactory.EnableStatusPills(_grid, 0);

            var bs = await rpt.GetBalanceSheetAsync(DateOnly.FromDateTime(DateTime.Today));

            // PFRS / PAS 1 current vs non-current grouping.
            foreach (var a in bs.CurrentAssets) _grid.Rows.Add("Current Asset", a.AccountCode, a.AccountName, a.Amount.ToString("N2"));
            _grid.Rows.Add("Current Asset", "", "TOTAL CURRENT ASSETS", bs.TotalCurrentAssets.ToString("N2"));
            foreach (var a in bs.NonCurrentAssets) _grid.Rows.Add("Non-Current Asset", a.AccountCode, a.AccountName, a.Amount.ToString("N2"));
            foreach (var l in bs.CurrentLiabilities) _grid.Rows.Add("Current Liability", l.AccountCode, l.AccountName, l.Amount.ToString("N2"));
            _grid.Rows.Add("Current Liability", "", "TOTAL CURRENT LIABILITIES", bs.TotalCurrentLiabilities.ToString("N2"));
            foreach (var l in bs.NonCurrentLiabilities) _grid.Rows.Add("Non-Current Liability", l.AccountCode, l.AccountName, l.Amount.ToString("N2"));
            foreach (var e in bs.Equity) _grid.Rows.Add("Equity", e.AccountCode, e.AccountName, e.Amount.ToString("N2"));

            _k1.Text = $"₱{bs.TotalAssets:N2}"; _k2.Text = $"₱{(bs.TotalLiabilities + bs.TotalEquityWithNetIncome):N2}"; _k3.Text = bs.IsBalanced ? "BALANCED ✓" : "CHECK";
            _lblFooter.Text = $"Total Assets: ₱{bs.TotalAssets:N2}   |   Liabilities + Equity: ₱{(bs.TotalLiabilities + bs.TotalEquityWithNetIncome):N2}   |   Net Working Capital: ₱{bs.NetWorkingCapital:N2}";
            _chart.Legend1 = "Balance"; _chart.Legend2 = null; _chart.Color2 = null;
            _chart.Items = new List<MultiBarChartControl.BarSeriesItem>
            {
                new("Assets", bs.TotalAssets), new("Liabilities", bs.TotalLiabilities), new("Equity", bs.TotalEquityWithNetIncome)
            };
        }
        _chart.Invalidate();
    }

    private void Export(bool pdf)
    {
        using var sfd = new SaveFileDialog { Filter = pdf ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = $"FinLedger_Statement.{(pdf ? "pdf" : "xlsx")}" };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        var title = _tabs.SelectedIndex == 0 ? "Trial Balance" : _tabs.SelectedIndex == 1 ? "Income Statement" : "Balance Sheet";
        var headers = _grid.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToArray();
        var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Cells.Cast<DataGridViewCell>().Select(c => c.Value?.ToString() ?? "").ToArray()).ToList();
        if (pdf) ExportService.ExportToPdf(sfd.FileName, title, _actor, headers, rows, _lblFooter.Text);
        else ExportService.ExportToExcel(sfd.FileName, title, _actor, headers, rows);
        UiFactory.Info("Report exported successfully.");
    }
}

public class TaxSummaryView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly ModernSelect _cmbPeriod;
    private readonly DataGridView _grid;
    private readonly Label _kOut, _kIn, _kNet, _kWt;
    private readonly MultiBarChartControl _chart;
    private List<FiscalPeriod> _periods = new();

    public TaxSummaryView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 185f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        (RoundedPanel Card, Label Val) MakeKpi(string t, Color tint)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = tint; c.Margin = new Padding(0, 0, 10, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(14, 20), IconKind = VectorIconKind.Percent, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(t, p, 8f, true, p.TextSecondary); l1.Location = new Point(62, 18);
            var l2 = UiFactory.Label("₱0.00", p, 14f, true); l2.Location = new Point(62, 38);
            c.Controls.AddRange(new Control[] { l1, l2 });
            return (c, l2);
        }
        var c1 = MakeKpi("OUTPUT VAT (SALES)", Theme.StatusSuccess); _kOut = c1.Val;
        var c2 = MakeKpi("INPUT VAT (BILLS)", Theme.ElectricBlue); _kIn = c2.Val;
        var c3 = MakeKpi("NET VAT POSITION", Theme.StatusWarning); _kNet = c3.Val;
        var c4 = MakeKpi("EWT / WVAT REMITTANCE", Theme.ElectricViolet); _kWt = c4.Val; c4.Card.Margin = new Padding(0);
        kpiRow.Controls.Add(c1.Card, 0, 0); kpiRow.Controls.Add(c2.Card, 1, 0); kpiRow.Controls.Add(c3.Card, 2, 0); kpiRow.Controls.Add(c4.Card, 3, 0);

        var chartCard = UiFactory.Card(p); chartCard.Dock = DockStyle.Fill; chartCard.Margin = new Padding(0, 0, 0, 10); chartCard.Padding = new Padding(16, 38, 16, 10);
        var cl = UiFactory.Label("TAX LIABILITY & CREDIT COMPARISON", p, 8.5f, true, p.TextSecondary); cl.Location = new Point(16, 12); chartCard.Controls.Add(cl);
        _chart = new MultiBarChartControl { Dock = DockStyle.Fill, Color1 = Theme.ElectricBlue, Legend1 = "Tax Amount (₱)", TextColor = p.TextSecondary, GridColor = p.Border };
        chartCard.Controls.Add(_chart);

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        _cmbPeriod = UiFactory.Combo(p, 165); _cmbPeriod.Margin = new Padding(0, 2, 10, 0); _cmbPeriod.SelectedIndexChanged += async (_, _) => await LoadAsync();
        var btnPdf = UiFactory.OutlineButton("Export PDF", p, 115);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 115);
        var btn2307 = UiFactory.OutlineButton("BIR 2307 / 1601-EQ", p, 150);
        bar.Controls.AddRange(new Control[] { _cmbPeriod, btnPdf, btnXls, btn2307 });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("Item", "Tax Position / Code");
        _grid.Columns.Add("Amt", "Amount (₱)"); _grid.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

        btnPdf.Click += (_, _) => Export(true);
        btnXls.Click += (_, _) => Export(false);
        btn2307.Click += async (_, _) => await ExportBir2307Async();

        root.Controls.Add(kpiRow, 0, 0); root.Controls.Add(chartCard, 0, 1);
        root.Controls.Add(UiFactory.WrapInTableCard(p, "Period Tax Compliance Summary", VectorIconKind.Percent, bar, _grid), 0, 2);
        Controls.Add(root);

        Load += async (_, _) =>
        {
            await using var db = _dbFactory();
            _periods = await db.FiscalPeriods.OrderBy(x => x.StartDate).ToListAsync();
            foreach (var fp in _periods) _cmbPeriod.Items.Add(fp.PeriodName);
            var today = DateOnly.FromDateTime(DateTime.Today);
            _cmbPeriod.SelectedIndex = Math.Max(0, _periods.FindIndex(x => today >= x.StartDate && today <= x.EndDate));
        };
    }

    private async Task LoadAsync()
    {
        if (_cmbPeriod.SelectedIndex < 0) return;
        await using var db = _dbFactory();
        var s = await new ReportingService(db).GetTaxSummaryAsync(_periods[_cmbPeriod.SelectedIndex].PeriodID);
        _kOut.Text = $"₱{s.OutputVAT:N2}"; _kIn.Text = $"₱{s.InputVAT:N2}";
        _kNet.Text = s.NetVATPayable >= 0 ? $"₱{s.NetVATPayable:N2}" : $"-₱{Math.Abs(s.NetVATPayable):N2}";
        _kWt.Text = $"₱{s.WithholdingByCode.Values.Sum():N2}";

        _grid.Rows.Clear();
        _grid.Rows.Add("Output VAT (Sales Invoices)", s.OutputVAT.ToString("N2"));
        _grid.Rows.Add("Input VAT (Vendor Bills)", s.InputVAT.ToString("N2"));
        _grid.Rows.Add(s.NetVATPayable >= 0 ? "Net VAT Payable" : "Excess Input VAT Credit", s.NetVATPayable.ToString("N2"));
        foreach (var kv in s.WithholdingByCode) _grid.Rows.Add($"Withholding Remittance ({kv.Key})", kv.Value.ToString("N2"));

        _chart.Items = new List<MultiBarChartControl.BarSeriesItem>
        {
            new("Output VAT", s.OutputVAT), new("Input VAT", s.InputVAT),
            new("Net VAT", Math.Abs(s.NetVATPayable)), new("Withholding", s.WithholdingByCode.Values.Sum())
        };
        _chart.Invalidate();
    }

    private async Task ExportBir2307Async()
    {
        if (_cmbPeriod.SelectedIndex < 0) return;
        await using var db = _dbFactory();
        var vendors = await db.Vendors
            .Where(v => v.Status == RecordStatus.Active)
            .OrderBy(v => v.VendorName)
            .ToListAsync();
        if (vendors.Count == 0) { UiFactory.Error("No active vendors available for BIR 2307."); return; }

        var mp = Theme.GetPalette(true);
        var (dlg, body) = UiFactory.CreateModal("BIR 2307 / 1601-EQ Export", 540, 260, mp, VectorIconKind.Percent);
        var lbl = UiFactory.Label("Select the payee/vendor to certify for the chosen quarter.", mp, 9f, false, mp.TextSecondary);
        lbl.Location = new Point(0, 10);
        var lblVendor = UiFactory.Label("Payee / Vendor", mp, 9f, false, mp.TextSecondary);
        lblVendor.Location = new Point(0, 42);
        var cmbVendor = UiFactory.Combo(mp, 484);
        foreach (var v in vendors) cmbVendor.Items.Add(v.VendorName);
        cmbVendor.SelectedIndex = 0;
        cmbVendor.Location = new Point(0, 64);
        var btnCancel = UiFactory.OutlineButton("Cancel", mp, 108, 36);
        btnCancel.Location = new Point(250, 128);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnExport = UiFactory.Button("Export 2307 PDF", Theme.ElectricBlue, Color.White, 146, 36);
        btnExport.Location = new Point(368, 128);
        btnExport.Click += async (_, _) =>
        {
            try
            {
                var vendor = vendors[Math.Max(0, cmbVendor.SelectedIndex)];
                var periodId = _periods[_cmbPeriod.SelectedIndex].PeriodID;
                var summary = await new ReportingService(db).GetBir2307SummaryAsync(vendor.VendorID, periodId);
                if (summary.Lines.Count == 0)
                {
                    UiFactory.Error($"No posted withholding transactions for {vendor.VendorName} in {summary.PeriodName}.");
                    return;
                }

                using var sfd = new SaveFileDialog
                {
                    Filter = "PDF|*.pdf",
                    FileName = $"BIR2307_{vendor.VendorCode}_{summary.PeriodName.Replace(' ', '_')}.pdf"
                };
                if (sfd.ShowDialog() != DialogResult.OK) return;
                ExportService.ExportBir2307Pdf(sfd.FileName, summary, _actor);
                UiFactory.Info("BIR 2307 / 1601-EQ schedule exported successfully.");
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while exporting BIR 2307. Please try again.");
            }
        };

        body.Controls.AddRange(new Control[] { lbl, lblVendor, cmbVendor, btnCancel, btnExport });
        dlg.ShowDialog();
    }

    private void Export(bool pdf)
    {
        using var sfd = new SaveFileDialog { Filter = pdf ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = $"Tax_Summary.{(pdf ? "pdf" : "xlsx")}" };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        var headers = new[] { "Tax Position / Code", "Amount" };
        var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r => r.Cells.Cast<DataGridViewCell>().Select(c => c.Value?.ToString() ?? "").ToArray()).ToList();
        if (pdf) ExportService.ExportToPdf(sfd.FileName, $"Tax Summary ({_cmbPeriod.SelectedItem})", _actor, headers, rows);
        else ExportService.ExportToExcel(sfd.FileName, $"Tax Summary ({_cmbPeriod.SelectedItem})", _actor, headers, rows);
        UiFactory.Info("Tax Summary exported successfully.");
    }
}
