using System.Drawing;
using System.Text.Json;
using System.Windows.Forms;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

public class NewExpenseClaimView : UserControl
{
    public NewExpenseClaimView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p, Action onSubmitted)
    {
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var card = UiFactory.Card(p); card.Location = new Point(0, 8); card.Size = new Size(940, 560);

        var lblHead = UiFactory.Label("Submit Expense Claim (with Receipt)", p, 13f, true, Theme.GetRoleAccent(actor.Role)); lblHead.Location = new Point(24, 20);
        var lblHint = UiFactory.Label("Add one row per expense line. Receipts may be attached per line.", p, 8.5f, false, p.TextMuted); lblHint.Location = new Point(24, 44);

        var grid = new DataGridView
        {
            Location = new Point(24, 70),
            Size = new Size(880, 286),
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            MultiSelect = false
        };
        var colAcct = new DataGridViewComboBoxColumn { HeaderText = "Expense Account", Width = 280 };
        var colDesc = new DataGridViewTextBoxColumn { HeaderText = "Itemized Description", Width = 320 };
        var colAmt = new DataGridViewTextBoxColumn { HeaderText = "Amount (₱)", Width = 120 };
        colAmt.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        var colReceipt = new DataGridViewTextBoxColumn { HeaderText = "Receipt", Width = 140, ReadOnly = true };
        grid.Columns.AddRange(new DataGridViewColumn[] { colAcct, colDesc, colAmt, colReceipt });
        UiFactory.StyleModalGrid(p, grid);

        var totalLabel = UiFactory.Label("Running Total: ₱0.00", p, 11.5f, true, Theme.GetRoleAccent(actor.Role));
        totalLabel.AutoSize = false; totalLabel.Size = new Size(420, 30); totalLabel.TextAlign = ContentAlignment.MiddleRight;
        totalLabel.Location = new Point(484, 368);

        var btnAttach = UiFactory.OutlineButton("Attach Receipt", p, 160, 38); btnAttach.Location = new Point(24, 364);
        btnAttach.IconKind = VectorIconKind.Receipt;
        var btnPreview = UiFactory.OutlineButton("Preview Receipt", p, 150, 38); btnPreview.Location = new Point(196, 364);
        btnPreview.IconKind = VectorIconKind.Book;
        var btnRemove = UiFactory.OutlineButton("Remove Line", p, 130, 38); btnRemove.Location = new Point(358, 364);

        var btnDraft = UiFactory.OutlineButton("Save Draft", p, 150, 46); btnDraft.Location = new Point(24, 458);
        var btnSubmit = UiFactory.Button("Submit for Approval", Theme.GetRoleAccent(actor.Role), Color.Black, 210, 46); btnSubmit.Location = new Point(190, 458);

        card.Controls.AddRange(new Control[] { lblHead, lblHint, grid, totalLabel, btnAttach, btnPreview, btnRemove, btnDraft, btnSubmit });
        Controls.Add(card);

        var accts = new List<ChartOfAccount>();
        var byDisplay = new Dictionary<string, ChartOfAccount>(StringComparer.Ordinal);

        void RecalculateTotal()
        {
            decimal total = 0m;
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                total += ParseAmount(r.Cells[2].Value);
            }
            totalLabel.Text = $"Running Total: ₱{total:N2}";
        }

        grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex == 2) RecalculateTotal();
        };
        grid.RowsRemoved += (_, _) => RecalculateTotal();
        grid.RowsAdded += (_, _) => RecalculateTotal();
        grid.DataError += (_, e) => e.ThrowException = false;

        Load += async (_, _) =>
        {
            await using var db = dbFactory();
            accts = await db.ChartOfAccounts.Where(a => a.AccountType == AccountType.Expense && a.Status == RecordStatus.Active).OrderBy(a => a.AccountCode).ToListAsync();
            colAcct.Items.Clear();
            byDisplay.Clear();
            foreach (var a in accts)
            {
                var display = $"{a.AccountCode} - {a.AccountName}";
                colAcct.Items.Add(display);
                byDisplay[display] = a;
            }
        };

        btnAttach.Click += (_, _) =>
        {
            var row = SelectedEditableRow(grid);
            if (row is null) { UiFactory.Error("Select a claim line first, then attach its receipt."); return; }
            using var ofd = new OpenFileDialog { Filter = "Receipts|*.png;*.jpg;*.jpeg;*.pdf" };
            if (ofd.ShowDialog() != DialogResult.OK) return;
            var fi = new FileInfo(ofd.FileName);
            if (fi.Length > 5 * 1024 * 1024) { UiFactory.Error("Receipt exceeds 5 MB limit."); return; }
            var dir = Path.Combine(AppContext.BaseDirectory, "uploads", "receipts");
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, $"{Guid.NewGuid():N}{fi.Extension}");
            File.Copy(ofd.FileName, dest, true);
            row.Tag = dest;
            row.Cells[3].Value = Path.GetFileName(dest);
        };

        btnPreview.Click += (_, _) =>
        {
            var row = SelectedEditableRow(grid);
            if (row?.Tag is not string path) { UiFactory.Error("No receipt is attached to the selected line."); return; }
            ReceiptViewer.Show(p, path);
        };

        btnRemove.Click += (_, _) =>
        {
            if (grid.SelectedRows.Count == 0) return;
            foreach (DataGridViewRow r in grid.SelectedRows)
                if (!r.IsNewRow) grid.Rows.Remove(r);
            RecalculateTotal();
        };

        async Task SaveClaimAsync(bool submit)
        {
            var lines = new List<ExpenseLineInput>();
            foreach (DataGridViewRow r in grid.Rows)
            {
                if (r.IsNewRow) continue;
                var display = r.Cells[0].Value?.ToString();
                var description = r.Cells[1].Value?.ToString()?.Trim();
                var amount = ParseAmount(r.Cells[2].Value);
                if (string.IsNullOrWhiteSpace(display) && string.IsNullOrWhiteSpace(description) && amount <= 0) continue;
                if (display is null || !byDisplay.TryGetValue(display, out var account))
                { UiFactory.Error("Every claim line needs a valid expense account."); return; }
                if (string.IsNullOrWhiteSpace(description))
                { UiFactory.Error("Every claim line needs a description."); return; }
                if (amount <= 0)
                { UiFactory.Error("Every claim line needs an amount greater than zero."); return; }
                lines.Add(new ExpenseLineInput(account.AccountID, amount, description, r.Tag as string));
            }
            if (lines.Count == 0) { UiFactory.Error("Add at least one expense line before saving."); return; }

            try
            {
                await using var db = dbFactory();
                var today = DateOnly.FromDateTime(DateTime.Today);
                var svc = new ExpenseBudgetService(db, new PostingService(db));
                var claim = await svc.CreateClaimAsync(actor.UserID, today, lines, submit);
                UiFactory.Info($"Expense claim {claim.ClaimNumber} saved ({(submit ? ClaimStatus.Submitted : ClaimStatus.Draft)}). Total ₱{lines.Sum(l => l.Amount):N2}.");
                onSubmitted();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while saving the expense claim. Please try again.");
            }
        }

        btnDraft.Click += async (_, _) => await SaveClaimAsync(false);
        btnSubmit.Click += async (_, _) => await SaveClaimAsync(true);
    }

    private static decimal ParseAmount(object? value)
    {
        if (value is null) return 0m;
        if (value is decimal d) return d;
        return decimal.TryParse(value.ToString()?.Replace(",", string.Empty), out var parsed) ? parsed : 0m;
    }

    private static DataGridViewRow? SelectedEditableRow(DataGridView grid)
    {
        if (grid.CurrentRow is null || grid.CurrentRow.IsNewRow) return null;
        return grid.CurrentRow;
    }
}

public class MyClaimsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly DataGridView _grid;

    public MyClaimsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnSubmit = UiFactory.Button("Submit Draft", Theme.BrandNavy, Color.White, 130);
        var btnView = UiFactory.OutlineButton("View Receipt", p, 130);
        btnView.IconKind = VectorIconKind.Receipt;
        bar.Controls.AddRange(new Control[] { btnSubmit, btnView });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("No", "Claim #"); _grid.Columns.Add("Date", "Date");
        _grid.Columns.Add("Desc", "Description");
        _grid.Columns.Add("Amt", "Total Amount"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Status", "Status"); _grid.Columns.Add("Notes", "Manager Remarks");

        btnView.Click += async (_, _) =>
        {
            if (_grid.SelectedRows.Count == 0) return;
            int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
            await using var db = _dbFactory();
            var path = await db.ExpenseLines
                .Where(l => l.ClaimID == id && l.ReceiptPath != null && l.ReceiptPath != "")
                .Select(l => l.ReceiptPath)
                .FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(path)) { UiFactory.Info("No receipt is attached to this claim."); return; }
            ReceiptViewer.Show(p, path);
        };

        btnSubmit.Click += async (_, _) =>
        {
            if (_grid.SelectedRows.Count == 0) return;
            int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
            try
            {
                await using var db = _dbFactory();
                await new ExpenseBudgetService(db, new PostingService(db))
                    .SubmitClaimAsync(id, _actor.UserID);
                await LoadAsync();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
            }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error("An unexpected error occurred while submitting the claim. Please try again.");
            }
        };

        Controls.Add(UiFactory.WrapInTableCard(p, "Operations & Management", VectorIconKind.Target, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.ExpenseClaims.Include(c => c.Lines).Where(c => c.UserID == _actor.UserID).OrderByDescending(c => c.ClaimID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var c in list) _grid.Rows.Add(c.ClaimID, c.ClaimNumber, c.SubmissionDate.ToString("yyyy-MM-dd"), c.Lines.FirstOrDefault()?.Description ?? "-", c.Lines.Sum(l => l.Amount).ToString("N2"), c.Status.ToString(), c.ApprovalNotes ?? "-");
    }
}

public class VendorDirectoryView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly DataGridView _grid;
    private readonly ModernTextBox _txtSearch;
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 250 };

    public VendorDirectoryView(Func<FinLedgerDbContext> dbFactory, Palette p)
    {
        _dbFactory = dbFactory;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        _txtSearch = UiFactory.Input(p, 300);
        _txtSearch.PlaceholderText = "Search vendor, code, TIN or payment terms...";
        _txtSearch.Margin = new Padding(0, 4, 12, 0);
        _searchTimer.Tick += async (_, _) => { _searchTimer.Stop(); await LoadAsync(); };
        _txtSearch.TextChanged += (_, _) => { _searchTimer.Stop(); _searchTimer.Start(); };
        var lblNote = UiFactory.Label("Read-only directory maintained by Finance.", p, 9f, false, p.TextMuted);
        lblNote.Margin = new Padding(4, 12, 0, 0);
        bar.Controls.AddRange(new Control[] { _txtSearch, lblNote });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Add("Code", "Vendor Code");
        _grid.Columns.Add("Name", "Vendor Name");
        _grid.Columns.Add("Terms", "Payment Terms");
        _grid.Columns.Add("TIN", "Tax ID (TIN)");
        _grid.Columns.Add("Email", "Email");
        _grid.Columns.Add("Contact", "Contact No.");
        _grid.Columns.Add("Address", "Address");
        _grid.Columns.Add("Status", "Status");
        var weights = new[] { 10f, 22f, 13f, 15f, 18f, 13f, 22f, 9f };
        for (int i = 0; i < weights.Length; i++) _grid.Columns[i].FillWeight = weights[i];
        UiFactory.EnableStatusPills(_grid, _grid.Columns.Count - 1);

        Controls.Add(UiFactory.WrapInTableCard(p, "Vendor Directory (Read-Only)", VectorIconKind.Users, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var vendors = await db.Vendors.AsNoTracking().OrderBy(v => v.VendorName).ToListAsync();
        var q = _txtSearch.Text.Trim();
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            foreach (var v in vendors)
            {
                var terms = $"Net {v.PaymentTerms} days";
                if (q.Length > 0 &&
                    !v.VendorName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !v.VendorCode.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !terms.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !(v.TaxID ?? string.Empty).Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !(v.Email ?? string.Empty).Contains(q, StringComparison.OrdinalIgnoreCase))
                    continue;
                _grid.Rows.Add(v.VendorCode, v.VendorName, terms, v.TaxID ?? "-",
                    v.Email ?? "-", v.ContactNo ?? "-", v.Address ?? "-", v.Status.ToString());
            }
        }
        finally
        {
            _grid.ResumeLayout();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _searchTimer.Stop();
            _searchTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}

public class ApprovalsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public ApprovalsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var btnApp = UiFactory.Button("Approve & Auto-Post", Theme.StatusSuccess, Color.Black, 175);
        var btnRej = UiFactory.Button("Reject Claim", Theme.StatusDanger, Color.White, 130);
        bar.Controls.AddRange(new Control[] { btnApp, btnRej });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 50;
        _grid.Columns.Add("No", "Claim #"); _grid.Columns.Add("Emp", "Employee");
        _grid.Columns.Add("Date", "Date"); _grid.Columns.Add("Desc", "Description");
        _grid.Columns.Add("Amt", "Amount"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Status", "Status");

        btnApp.Click += async (_, _) => await DecideAsync(true);
        btnRej.Click += async (_, _) => await DecideAsync(false);
        Controls.Add(UiFactory.WrapInTableCard(p, "Operations & Management", VectorIconKind.Target, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.ExpenseClaims.Include(c => c.User).Include(c => c.Lines).OrderByDescending(c => c.ClaimID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var c in list) _grid.Rows.Add(c.ClaimID, c.ClaimNumber, c.User.FullName, c.SubmissionDate.ToString("yyyy-MM-dd"), c.Lines.FirstOrDefault()?.Description ?? "-", c.Lines.Sum(l => l.Amount).ToString("N2"), c.Status.ToString());
    }

    private async Task DecideAsync(bool approve)
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var smart = new SmartEngineService(db);
        var svc = new ExpenseBudgetService(db, new PostingService(db), smart);
        try
        {
            if (approve)
            {
                if (!UiFactory.Confirm("Approve Expense Claim", "Approving auto-posts this expense to the General Ledger and updates department budgets. Continue?")) return;
                var je = await svc.ApproveClaimAsync(id, _actor.UserID, DateOnly.FromDateTime(DateTime.Today), "Approved by Finance Manager");
                UiFactory.Info($"Claim approved and posted as {je.EntryNumber}.");
            }
            else
            {
                var reason = UiFactory.PromptInput("Reject Expense Claim", "Enter rejection remarks for the employee:", "Insufficient documentation", _p);
                if (string.IsNullOrWhiteSpace(reason)) return;
                await svc.RejectClaimAsync(id, _actor.UserID, reason);
            }
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
    }
}

public class BudgetsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;
    private readonly ModernSelect _cmbPeriod;
    private List<FiscalPeriod> _periods = new();

    public BudgetsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        _cmbPeriod = UiFactory.Combo(p, 150);
        _cmbPeriod.SelectedIndexChanged += async (_, _) => await LoadAsync();
        var btnSet = UiFactory.Button("+ Set Budget", Theme.BrandNavy, Color.White, 125);
        var btnCopy = UiFactory.OutlineButton("Copy Previous Quarter", p, 170);
        bar.Controls.AddRange(new Control[] { _cmbPeriod, btnSet, btnCopy });

        _grid = UiFactory.Grid(p); _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("Period", "Period"); _grid.Columns.Add("Dept", "Department");
        _grid.Columns.Add("Acct", "Account");
        _grid.Columns.Add("Amt", "Budget Amount"); _grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

        btnSet.Click += async (_, _) => await SetBudgetDialogAsync();
        btnCopy.Click += async (_, _) => await CopyPriorAsync();
        Controls.Add(UiFactory.WrapInTableCard(p, "Operations & Management", VectorIconKind.Target, bar, _grid));
        Load += async (_, _) =>
        {
            await using var db = _dbFactory();
            _periods = await db.FiscalPeriods.OrderBy(x => x.StartDate).ToListAsync();
            foreach (var fp in _periods) _cmbPeriod.Items.Add(fp.PeriodName);
            _cmbPeriod.SelectedIndex = Math.Max(0, FiscalPeriodSelection.CurrentIndex(_periods));
        };
    }

    private async Task LoadAsync()
    {
        if (_cmbPeriod.SelectedIndex < 0) return;
        var pid = _periods[_cmbPeriod.SelectedIndex].PeriodID;
        await using var db = _dbFactory();
        var list = await db.Budgets.Include(b => b.Period).Include(b => b.Department).Include(b => b.Account).Where(b => b.PeriodID == pid).OrderBy(b => b.Department.DepartmentName).ToListAsync();
        _grid.Rows.Clear();
        foreach (var b in list) _grid.Rows.Add(b.Period.PeriodName, b.Department.DepartmentName, $"{b.Account.AccountCode} - {b.Account.AccountName}", b.BudgetAmount.ToString("N2"));
    }

    private async Task SetBudgetDialogAsync()
    {
        await using var db = _dbFactory();
        var depts = await db.Departments.Where(d => d.Status == RecordStatus.Active).ToListAsync();
        var accts = await db.ChartOfAccounts.Where(a => a.AccountType == AccountType.Expense && a.Status == RecordStatus.Active).ToListAsync();
        using var dlg = new Form { Text = "Set Department Budget", Size = new Size(390, 290), StartPosition = FormStartPosition.CenterParent, BackColor = _p.Surface };
        var cD = UiFactory.Combo(_p, 320); cD.Location = new Point(24, 38); foreach (var d in depts) cD.Items.Add(d.DepartmentName); cD.SelectedIndex = 0;
        var cA = UiFactory.Combo(_p, 320); cA.Location = new Point(24, 96); foreach (var a in accts) cA.Items.Add($"{a.AccountCode} - {a.AccountName}"); cA.SelectedIndex = 0;
        var num = UiFactory.NumberInput(_p, 320); num.Location = new Point(2, 148); num.Value = 100000;;
        var btn = UiFactory.Button("Save Budget", Theme.BrandNavy, Color.White, 120); btn.Location = new Point(224, 200);
        dlg.Controls.AddRange(new Control[] { cD, cA, num, btn });
        btn.Click += async (_, _) =>
        {
            try
            {
                var pid = _periods[_cmbPeriod.SelectedIndex].PeriodID;
                var did = depts[cD.SelectedIndex].DepartmentID;
                var aid = accts[cA.SelectedIndex].AccountID;
                var ex = await db.Budgets.FirstOrDefaultAsync(b => b.PeriodID == pid && b.DepartmentID == did && b.AccountID == aid);
                await new BudgetService(db, new SmartEngineService(db))
                    .SaveBudgetAsync(ex?.BudgetID, pid, did, aid, num.Value, _actor.UserID);
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex2)
            {
                UiFactory.Error(ex2.Message);
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex2));
            }
            catch (Exception ex2)
            {
                DbErrorTranslator.LogError(ex2);
                UiFactory.Error("An unexpected error occurred while saving the budget. Please try again.");
            }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task CopyPriorAsync()
    {
        if (_cmbPeriod.SelectedIndex <= 0) { UiFactory.Error("Select a quarter that has a previous quarter."); return; }
        var curr = _periods[_cmbPeriod.SelectedIndex];
        try
        {
            await using var db = _dbFactory();
            var copied = await new BudgetService(db, new SmartEngineService(db))
                .CopyFromPreviousPeriodAsync(curr.PeriodID, _actor.UserID);
            if (copied == 0)
                UiFactory.Info("No budgets were copied because the target period already has matching entries.");
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            UiFactory.Error(ex.Message);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error(DbErrorTranslator.ToFriendlyMessage(ex));
        }
        catch (Exception ex)
        {
            DbErrorTranslator.LogError(ex);
            UiFactory.Error("An unexpected error occurred while copying budgets. Please try again.");
        }
    }
}

public class BudgetVsActualView : UserControl
{
    public BudgetVsActualView(Func<FinLedgerDbContext> dbFactory, Palette p)
    {
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 195f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 3; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        (RoundedPanel Card, Label Val) MakeKpi(string t, VectorIconKind ic, Color tint)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = tint; c.Margin = new Padding(0, 0, 10, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(16, 20), IconKind = ic, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(t, p, 8f, true, p.TextSecondary); l1.Location = new Point(66, 18);
            var l2 = UiFactory.Label("₱0.00", p, 15f, true); l2.Location = new Point(66, 38);
            c.Controls.AddRange(new Control[] { l1, l2 }); return (c, l2);
        }
        var c1 = MakeKpi("TOTAL BUDGET CAP", VectorIconKind.Target, Theme.ElectricBlue);
        var c2 = MakeKpi("TOTAL ACTUAL SPEND", VectorIconKind.Coins, Theme.StatusWarning);
        var c3 = MakeKpi("REMAINING ALLOWANCE", VectorIconKind.Scale, Theme.StatusSuccess); c3.Card.Margin = new Padding(0);
        kpiRow.Controls.Add(c1.Card, 0, 0); kpiRow.Controls.Add(c2.Card, 1, 0); kpiRow.Controls.Add(c3.Card, 2, 0);

        var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72f)); mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));

        var barCard = UiFactory.Card(p); barCard.Dock = DockStyle.Fill; barCard.Margin = new Padding(0, 0, 10, 0); barCard.Padding = new Padding(16, 38, 16, 10);
        var bl = UiFactory.Label("BUDGET vs ACTUAL SPEND BY ACCOUNT", p, 8.5f, true, p.TextSecondary); bl.Location = new Point(16, 12); barCard.Controls.Add(bl);
        var chart = new MultiBarChartControl { Dock = DockStyle.Fill, Color1 = Theme.ElectricBlue, Color2 = Theme.StatusWarning, Legend1 = "Budget", Legend2 = "Actual", TextColor = p.TextSecondary, GridColor = p.Border };
        barCard.Controls.Add(chart);

        var ringCard = UiFactory.Card(p); ringCard.Dock = DockStyle.Fill; ringCard.Padding = new Padding(16);
        var rl = UiFactory.Label("UTILIZATION", p, 8.5f, true, p.TextSecondary); rl.Location = new Point(16, 12); ringCard.Controls.Add(rl);
        var gauge = new DonutGaugeControl { Location = new Point(22, 54), Size = new Size(210, 80), RingColor = Theme.StatusWarning, RingEndColor = Theme.StatusDanger, TrackColor = p.Elevated, Caption = "Overall Used", ValueLabel = "0%", ValueTextColor = p.TextPrimary, CaptionTextColor = p.TextSecondary };
        ringCard.Controls.Add(gauge);
        mid.Controls.Add(barCard, 0, 0); mid.Controls.Add(ringCard, 1, 0);

        var grid = UiFactory.Grid(p);
        grid.Columns.Add("Dept", "Department"); grid.Columns.Add("Acct", "Account");
        grid.Columns.Add("Bud", "Budget"); grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Act", "Actual"); grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Rem", "Remaining"); grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Pct", "Used %"); grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Stat", "Status");
        UiFactory.EnableStatusPills(grid, 6);

        root.Controls.Add(kpiRow, 0, 0); root.Controls.Add(mid, 0, 1);
        root.Controls.Add(UiFactory.WrapInTableCard(p, "Budget vs Actual Tracking", VectorIconKind.Target, null, grid), 0, 2);
        Controls.Add(root);

        Load += async (_, _) =>
        {
            await using var db = dbFactory();
            var today = DateOnly.FromDateTime(DateTime.Today);
            var curr = await db.FiscalPeriods.FirstOrDefaultAsync(fp => today >= fp.StartDate && today <= fp.EndDate)
                ?? await db.FiscalPeriods.OrderByDescending(fp => fp.StartDate).FirstAsync();
            var smart = new SmartEngineService(db);
            var list = await db.Budgets.Include(b => b.Department).Include(b => b.Account).Where(b => b.PeriodID == curr.PeriodID).ToListAsync();
            decimal totB = 0, totA = 0;
            foreach (var b in list)
            {
                var act = await smart.GetActualSpendAsync(b.AccountID, b.DepartmentID, curr.StartDate, curr.EndDate);
                totB += b.BudgetAmount; totA += act;
                var pct = b.BudgetAmount > 0 ? Math.Round(act / b.BudgetAmount * 100m, 1) : 0m;
                var st = pct >= 100m ? "Critical (Exceeded)" : pct >= 80m ? "Warning (>=80%)" : "On Track";
                grid.Rows.Add(b.Department.DepartmentName, $"{b.Account.AccountCode} {b.Account.AccountName}", b.BudgetAmount.ToString("N2"), act.ToString("N2"), (b.BudgetAmount - act).ToString("N2"), $"{pct}%", st);
                chart.Items.Add(new MultiBarChartControl.BarSeriesItem(b.Account.AccountCode, b.BudgetAmount, act));
            }
            c1.Val.Text = $"₱{totB:N2}"; c2.Val.Text = $"₱{totA:N2}"; c3.Val.Text = $"₱{(totB - totA):N2}";
            var used = totB > 0 ? (float)(totA / totB * 100m) : 0f;
            gauge.Percent = Math.Min(100f, used); gauge.ValueLabel = $"{used:N1}%";
            chart.Invalidate(); gauge.Invalidate();
        };
    }
}
public class QoQComparisonView : UserControl
{
    public QoQComparisonView(Func<FinLedgerDbContext> dbFactory, Palette p)
    {
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 260 };
        var grid = UiFactory.Grid(p); grid.Dock = DockStyle.Fill;
        grid.Columns.Add("Dept", "Department"); grid.Columns.Add("Acct", "Expense Account");
        grid.Columns.Add("Prior", "Prior Period"); grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Curr", "Current Period"); grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Chg", "Change"); grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Pct", "QoQ %");

        var drvGrid = UiFactory.Grid(p); drvGrid.Dock = DockStyle.Fill;
        drvGrid.Columns.Add("Rank", "#"); drvGrid.Columns[0].Width = 40;
        drvGrid.Columns.Add("Driver", "Top Contributing Driver"); drvGrid.Columns.Add("Prior", "Prior");
        drvGrid.Columns.Add("Curr", "Current"); drvGrid.Columns.Add("Chg", "Change");
        drvGrid.Columns.Add("Share", "Share %"); drvGrid.Columns.Add("Class", "Suggestion Class");

        var pairs = new List<(int AcctId, int DeptId)>();
        FiscalPeriod? q4 = null, q3 = null;

        grid.SelectionChanged += async (_, _) =>
        {
            if (grid.SelectedRows.Count == 0 || q4 is null) return;
            var idx = grid.SelectedRows[0].Index;
            if (idx >= pairs.Count) return;
            await using var db = dbFactory();
            var (top5, _, _) = await new SmartEngineService(db).RankTopCostDriversAsync(pairs[idx].AcctId, pairs[idx].DeptId, q4, q3);
            drvGrid.Rows.Clear();
            foreach (var d in top5) drvGrid.Rows.Add(d.Rank, d.Driver, d.Prior.ToString("N2"), d.Current.ToString("N2"), d.Change.ToString("N2"), $"{d.SharePct}%", d.Classification);
        };

        split.Panel1.Controls.Add(grid); split.Panel2.Controls.Add(drvGrid);
        Controls.Add(split);

        Load += async (_, _) =>
        {
            await using var db = dbFactory();
            var periods = await db.FiscalPeriods.OrderBy(fp => fp.StartDate).ToListAsync();
            q4 = FiscalPeriodSelection.Current(periods);
            q3 = FiscalPeriodSelection.Previous(periods, q4);
            if (q4 is null) return;
            grid.Columns[2].HeaderText = q3 is null ? "Prior Period" : $"{q3.PeriodName} (Prior)";
            grid.Columns[3].HeaderText = $"{q4.PeriodName} (Current)";
            var smart = new SmartEngineService(db);
            var depts = await db.Departments.ToListAsync();
            var accts = await db.ChartOfAccounts.Where(a => a.AccountType == AccountType.Expense).ToListAsync();
            foreach (var d in depts)
                foreach (var a in accts)
                {
                    var c = await smart.GetActualSpendAsync(a.AccountID, d.DepartmentID, q4.StartDate, q4.EndDate);
                    var pr = q3 is null ? 0m : await smart.GetActualSpendAsync(a.AccountID, d.DepartmentID, q3.StartDate, q3.EndDate);
                    if (c == 0 && pr == 0) continue;
                    pairs.Add((a.AccountID, d.DepartmentID));
                    var pct = pr == 0 ? "New" : $"{((c - pr) / pr * 100m):F1}%";
                    grid.Rows.Add(d.DepartmentName, $"{a.AccountCode} {a.AccountName}", pr.ToString("N2"), c.ToString("N2"), (c - pr).ToString("N2"), pct);
                }
        };
    }
}

public class ProjectionsView : UserControl
{
    public ProjectionsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        Dock = DockStyle.Fill; BackColor = p.Canvas;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 215f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        (RoundedPanel Card, Label Val) MakeKpi(string t, VectorIconKind ic, Color tint)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = tint; c.Margin = new Padding(0, 0, 10, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(14, 20), IconKind = ic, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(t, p, 8f, true, p.TextSecondary); l1.Location = new Point(62, 18);
            var l2 = UiFactory.Label("₱0.00", p, 13.5f, true); l2.Location = new Point(62, 38);
            c.Controls.AddRange(new Control[] { l1, l2 }); return (c, l2);
        }
        var k1 = MakeKpi("PROJECTED REVENUE", VectorIconKind.TrendUp, Theme.StatusSuccess);
        var k2 = MakeKpi("PROJECTED SPEND", VectorIconKind.Coins, Theme.StatusWarning);
        var k3 = MakeKpi("PROJECTED NET RESULT", VectorIconKind.Scale, Theme.ElectricBlue);
        var k4 = MakeKpi("MODEL RELIABILITY (R²)", VectorIconKind.Target, Theme.ElectricViolet); k4.Card.Margin = new Padding(0);
        kpiRow.Controls.Add(k1.Card, 0, 0); kpiRow.Controls.Add(k2.Card, 1, 0); kpiRow.Controls.Add(k3.Card, 2, 0); kpiRow.Controls.Add(k4.Card, 3, 0);

        var mid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f)); mid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

        var waveCard = UiFactory.Card(p); waveCard.Dock = DockStyle.Fill; waveCard.Margin = new Padding(0, 0, 10, 0); waveCard.Padding = new Padding(16, 38, 16, 10);
        var wl = UiFactory.Label("LINEAR REGRESSION SPEND TRAJECTORY vs BUDGET CAP", p, 8.5f, true, p.TextSecondary); wl.Location = new Point(16, 12); waveCard.Controls.Add(wl);
        var wave = new AreaWaveChartControl { Dock = DockStyle.Fill, WaveColor = Theme.ElectricViolet, TextColor = p.TextSecondary, GridColor = p.Border };
        waveCard.Controls.Add(wave);

        var barCard = UiFactory.Card(p); barCard.Dock = DockStyle.Fill; barCard.Padding = new Padding(16, 38, 16, 10);
        var bl = UiFactory.Label("NEXT-QUARTER PROJECTED vs BUDGET CAP", p, 8.5f, true, p.TextSecondary); bl.Location = new Point(16, 12); barCard.Controls.Add(bl);
        var bChart = new MultiBarChartControl { Dock = DockStyle.Fill, Color1 = Theme.StatusWarning, Color2 = Theme.ElectricBlue, Legend1 = "Projected", Legend2 = "Budget Cap", TextColor = p.TextSecondary, GridColor = p.Border };
        barCard.Controls.Add(bChart);
        mid.Controls.Add(waveCard, 0, 0); mid.Controls.Add(barCard, 1, 0);

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnPdf = UiFactory.OutlineButton("Export PDF", p, 110);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 110);
        bar.Controls.AddRange(new Control[] { btnPdf, btnXls });

        var grid = UiFactory.Grid(p);
        grid.Columns.Add("Dept", "Department"); grid.Columns.Add("Acct", "Expense Account");
        grid.Columns.Add("Slope", "Slope (b)"); grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Proj", "Next Qtr Projected"); grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("R2", "R²");
        grid.Columns.Add("Cap", "Next Qtr Budget"); grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.Columns.Add("Pct", "Projected Used %");
        grid.Columns.Add("Stat", "Status");
        UiFactory.EnableStatusPills(grid, 7);

        root.Controls.Add(kpiRow, 0, 0); root.Controls.Add(mid, 0, 1);
        root.Controls.Add(UiFactory.WrapInTableCard(p, "Next-Quarter Least-Squares Projections", VectorIconKind.TrendUp, bar, grid), 0, 2);
        Controls.Add(root);

        Load += async (_, _) =>
        {
            await using var db = dbFactory();
            var today = DateOnly.FromDateTime(DateTime.Today);
            var nextP = await db.FiscalPeriods.Where(fp => fp.StartDate > today).OrderBy(fp => fp.StartDate).FirstOrDefaultAsync();
            if (nextP is null) return;
            var hist = await db.FiscalPeriods.Where(fp => fp.StartDate < nextP.StartDate).OrderByDescending(fp => fp.StartDate).Take(4).ToListAsync();
            hist.Reverse();

            // Revenue projection
            var revSeries = new List<decimal>();
            foreach (var hp in hist)
                revSeries.Add(await db.JournalLines.Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.Account.AccountType == AccountType.Revenue && l.JournalEntry.PostingDate >= hp.StartDate && l.JournalEntry.PostingDate <= hp.EndDate).SumAsync(l => l.Credit - l.Debit));
            var revReg = SmartEngineService.ComputeLinearRegression(revSeries);

            var smart = new SmartEngineService(db);
            var budgets = await db.Budgets.Include(b => b.Department).Include(b => b.Account).Where(b => b.PeriodID == nextP.PeriodID).ToListAsync();
            decimal totSpend = 0; double? lastR2 = null;
            foreach (var nb in budgets)
            {
                var series = new List<decimal>();
                foreach (var hp in hist) series.Add(await smart.GetActualSpendAsync(nb.AccountID, nb.DepartmentID, hp.StartDate, hp.EndDate));
                var reg = SmartEngineService.ComputeLinearRegression(series);
                totSpend += reg.Projection; lastR2 = reg.RSquared;
                var pct = nb.BudgetAmount > 0 ? Math.Round(reg.Projection / nb.BudgetAmount * 100m, 1) : 0m;
                grid.Rows.Add(nb.Department.DepartmentName, $"{nb.Account.AccountCode} {nb.Account.AccountName}", reg.Slope.ToString("N0"), reg.Projection.ToString("N2"), reg.RSquared?.ToString("F2") ?? "Low", nb.BudgetAmount.ToString("N2"), $"{pct}%", pct > 100 ? "Critical (Overrun)" : "On Track");

                bChart.Items.Add(new MultiBarChartControl.BarSeriesItem(nb.Account.AccountCode, reg.Projection, nb.BudgetAmount));
                wave.Labels = hist.Select(h => h.PeriodName).Concat(new[] { nextP.PeriodName + "*" }).ToArray();
                wave.Values = series.Select(s => (float)s).Concat(new[] { (float)reg.Projection }).ToArray();
                wave.CapValue = (float)nb.BudgetAmount;
            }
            k1.Val.Text = $"₱{revReg.Projection:N2}";
            k2.Val.Text = $"₱{totSpend:N2}";
            k3.Val.Text = $"₱{(revReg.Projection - totSpend):N2}";
            k4.Val.Text = lastR2.HasValue ? $"{lastR2:F2} (High)" : "N/A";
            wave.Invalidate(); bChart.Invalidate();
        };

        void DoExport(bool pdf)
        {
            using var sfd = new SaveFileDialog { Filter = pdf ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = $"Projections.{(pdf ? "pdf" : "xlsx")}" };
            if (sfd.ShowDialog() != DialogResult.OK) return;
            var headers = grid.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText).ToArray();
            var rows = grid.Rows.Cast<DataGridViewRow>().Select(r => r.Cells.Cast<DataGridViewCell>().Select(c => c.Value?.ToString() ?? "").ToArray()).ToList();
            if (pdf) ExportService.ExportToPdf(sfd.FileName, "Next-Quarter Linear Regression Projections", actor, headers, rows);
            else ExportService.ExportToExcel(sfd.FileName, "Next-Quarter Linear Regression Projections", actor, headers, rows);
            UiFactory.Info("Export saved.");
        }
        btnPdf.Click += (_, _) => DoExport(true);
        btnXls.Click += (_, _) => DoExport(false);
    }
}
public class SmartAlertsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly Action<string>? _navigateTo;
    private readonly DataGridView _grid;
    private readonly DataGridView _drvGrid;
    private readonly FlowLayoutPanel _reasonFeed;
    private readonly RoundedPanel _emptyState;
    private readonly ModernButton _btnGoPrimary;
    private readonly ModernButton _btnGoSecondary;
    private string _primaryTarget = "QoQ Comparison";
    private string _secondaryTarget = "Budgets & Limits";

    public SmartAlertsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p, Action<string>? navigateTo = null)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p; _navigateTo = navigateTo;
        Dock = DockStyle.Fill; BackColor = p.Canvas; AutoScroll = true;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnRun = UiFactory.Button("Run Smart Engine Now", Theme.ElectricBlue, Color.White, 175);
        var btnDismiss = UiFactory.OutlineButton("Dismiss Alert", p, 125);
        bar.Controls.AddRange(new Control[] { btnRun, btnDismiss });

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, MinimumSize = new Size(900, 620) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 48;
        _grid.Columns.Add("Date", "Date"); _grid.Columns.Add("Rule", "Rule");
        _grid.Columns.Add("Sev", "Severity"); _grid.Columns.Add("Msg", "Alert Headline");
        _grid.Columns.Add("Dis", "Dismissed");
        _grid.Columns.Add("Json", "Details"); _grid.Columns[6].Visible = false;
        UiFactory.EnableStatusPills(_grid, 3, 5);

        _emptyState = UiFactory.EmptyStateCard(
            p,
            VectorIconKind.Check,
            "There are zero alerts right now.",
            "The Smart Engine has not raised any budget, cost-surge or overrun alerts for your queue.",
            Theme.StatusSuccess);

        var topCard = UiFactory.WrapInTableCard(p, "Smart Cost & Predictive Overrun Alerts", VectorIconKind.Bell, bar, _grid, _emptyState);
        topCard.Margin = new Padding(0, 0, 0, 12);

        var botSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        botSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

        _drvGrid = UiFactory.Grid(p);
        _drvGrid.Columns.Add("Driver", "Top Driver"); _drvGrid.Columns.Add("Prior", "Prior");
        _drvGrid.Columns.Add("Curr", "Current"); _drvGrid.Columns.Add("Chg", "Change");
        _drvGrid.Columns.Add("Share", "Share %"); _drvGrid.Columns.Add("Class", "Class");
        UiFactory.EnableStatusPills(_drvGrid, 5);
        var drvCard = UiFactory.WrapInTableCard(p, "Top Contributing Cost Drivers", VectorIconKind.Chart, null, _drvGrid);
        drvCard.Margin = new Padding(0, 0, 12, 0);

        // Dynamic Rich Smart Reasoning Card (Icons, Bold Headers, Scrollable, Zero Text Clipping)
        var reasonCard = UiFactory.Card(p); reasonCard.Dock = DockStyle.Fill; reasonCard.CornerGlowColor = Theme.StatusWarning; reasonCard.Padding = new Padding(18, 16, 18, 14);
        var rHead = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.Transparent };
        rHead.Controls.Add(new IconBadgeControl { Location = new Point(0, 0), Size = new Size(32, 32), IconKind = VectorIconKind.Alert, BadgeBg = Color.FromArgb(32, Theme.StatusWarning), SymbolColor = Theme.StatusWarning });
        var rTitle = UiFactory.Label("Smart Reasoning & Validation Guide", p, 11f, true); rTitle.Location = new Point(42, 6);
        rHead.Controls.Add(rTitle);

        var navRow = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, BackColor = Color.Transparent, Padding = new Padding(0, 6, 0, 0) };
        _btnGoPrimary = UiFactory.Button("Go to QoQ Comparison →", Theme.ElectricBlue, Color.White, 195, 36);
        _btnGoSecondary = UiFactory.OutlineButton("Go to Budgets →", p, 165, 36);
        _btnGoPrimary.Click += (_, _) => _navigateTo?.Invoke(_primaryTarget);
        _btnGoSecondary.Click += (_, _) => _navigateTo?.Invoke(_secondaryTarget);
        navRow.Controls.AddRange(new Control[] { _btnGoPrimary, _btnGoSecondary });

        _reasonFeed = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        _reasonFeed.SizeChanged += (_, _) => { foreach (Control c in _reasonFeed.Controls) c.Width = Math.Max(220, _reasonFeed.ClientSize.Width - 22); };

        reasonCard.Controls.Add(_reasonFeed);
        reasonCard.Controls.Add(navRow);
        reasonCard.Controls.Add(rHead);

        botSplit.Controls.Add(drvCard, 0, 0);
        botSplit.Controls.Add(reasonCard, 1, 0);

        _grid.SelectionChanged += (_, _) => ParseSelectedInsight();

        btnRun.Click += async (_, _) =>
        {
            await using var db = _dbFactory();
            var today = DateOnly.FromDateTime(DateTime.Today);
            var curr = await db.FiscalPeriods.FirstOrDefaultAsync(fp => today >= fp.StartDate && today <= fp.EndDate)
                ?? await db.FiscalPeriods.OrderByDescending(fp => fp.StartDate).FirstAsync();
            await new SmartEngineService(db).EvaluateAllAsync(curr.PeriodID, today);
            await LoadAsync();
        };
        btnDismiss.Click += async (_, _) =>
        {
            if (_grid.SelectedRows.Count == 0) return;
            int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
            await using var db = _dbFactory();
            try
            {
                await new SmartEngineService(db).DismissAlertAsync(id, _actor.UserID);
                await LoadAsync();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
        };

        layout.Controls.Add(topCard, 0, 0);
        layout.Controls.Add(botSplit, 0, 1);
        Controls.Add(layout);
        Load += async (_, _) => await LoadAsync();
    }

    private void AddInsightBlock(VectorIconKind icon, Color tint, string heading, string bodyText)
    {
        int w = Math.Max(260, _reasonFeed.ClientSize.Width - 22);
        var card = new RoundedPanel { Width = w, AutoSize = true, MinimumSize = new Size(w, 54), BackColor = _p.Elevated, BorderColor = Color.FromArgb(70, tint), Radius = 12, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 0, 0, 8) };
        var ic = new IconBadgeControl { Location = new Point(10, 10), Size = new Size(28, 28), IconKind = icon, BadgeBg = Color.FromArgb(30, tint), SymbolColor = tint };
        var hLbl = new Label { Text = heading, UseMnemonic = false, ForeColor = tint, BackColor = Color.Transparent, Font = Theme.UiFont(8.5f, true), AutoSize = true, Location = new Point(46, 8) };
        var bLbl = new Label { Text = bodyText, UseMnemonic = false, ForeColor = _p.TextPrimary, BackColor = Color.Transparent, Font = Theme.UiFont(9f), AutoSize = true, MaximumSize = new Size(w - 60, 0), Location = new Point(46, 26) };
        card.Controls.AddRange(new Control[] { ic, hLbl, bLbl });
        _reasonFeed.Controls.Add(card);
    }

    private void ParseSelectedInsight()
    {
        if (_grid.SelectedRows.Count == 0) return;
        var rule = _grid.SelectedRows[0].Cells[2].Value?.ToString() ?? "";
        var headline = _grid.SelectedRows[0].Cells[4].Value?.ToString() ?? "";
        var raw = _grid.SelectedRows[0].Cells[6].Value?.ToString() ?? "{}";
        _drvGrid.Rows.Clear(); _reasonFeed.Controls.Clear();

        (_primaryTarget, _secondaryTarget, string why, string whereTo) = rule switch
        {
            "COST_SURGE_QOQ" => ("QoQ Comparison", "Budget vs Actual",
                "Department spending jumped more than 15% compared to the previous quarter.",
                "Inspect vendor bills and claims in 'QoQ Comparison', or check remaining allowance in 'Budget vs Actual'."),
            "PREDICTED_OVERRUN" => ("Projections", "Budgets & Limits",
                "Least-squares linear regression projects next-quarter spend will exceed 100% of its budget cap.",
                "Verify slope & R² in 'Projections', then adjust caps in 'Budgets & Limits' or trim recurring spend."),
            _ => ("Budget vs Actual", "Approval Queue",
                "Actual spend reached or exceeded the configured budget warning/limit threshold.",
                "Check account utilization in 'Budget vs Actual' or pause non-essential approvals in 'Approval Queue'.")
        };
        _btnGoPrimary.Text = $"Go to {_primaryTarget} →";
        _btnGoSecondary.Text = $"Go to {_secondaryTarget} →";

        AddInsightBlock(VectorIconKind.Alert, Theme.StatusWarning, "WHY THIS TRIGGERED", $"{headline}\n{why}");
        AddInsightBlock(VectorIconKind.Target, Theme.ElectricBlue, "WHERE TO VALIDATE", whereTo);

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("topDrivers", out var drvs) && drvs.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in drvs.EnumerateArray())
                {
                    var name = d.TryGetProperty("Driver", out var n1) ? n1.GetString() : "-";
                    var pr = d.TryGetProperty("Prior", out var p1) ? p1.GetDecimal() : 0m;
                    var cu = d.TryGetProperty("Current", out var c1) ? c1.GetDecimal() : 0m;
                    var ch = d.TryGetProperty("Change", out var h1) ? h1.GetDecimal() : 0m;
                    var sh = d.TryGetProperty("SharePct", out var s1) ? s1.GetDecimal() : 0m;
                    var cl = d.TryGetProperty("Classification", out var l1) ? l1.GetString() : "-";
                    _drvGrid.Rows.Add(name ?? "-", $"₱{pr:N2}", $"₱{cu:N2}", $"₱{ch:N2}", $"{sh:N1}%", cl ?? "-");
                }
            }
            if (doc.RootElement.TryGetProperty("suggestions", out var sugs) && sugs.ValueKind == JsonValueKind.Array)
            {
                var lines = sugs.EnumerateArray().Select(s => "• " + s.GetString()).ToList();
                if (lines.Count > 0) AddInsightBlock(VectorIconKind.Check, Theme.StatusSuccess, "AUTOMATED SUGGESTIONS", string.Join("\n", lines));
            }
        }
        catch { }
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.SystemAlerts.Include(a => a.Rule).Where(a => a.UserID == _actor.UserID).OrderByDescending(a => a.AlertID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var a in list) _grid.Rows.Add(a.AlertID, a.DateCreated.ToString("yyyy-MM-dd"), a.Rule.RuleCode, a.Rule.Severity.ToString(), a.Message, a.IsDismissed, a.DetailsAndSuggestions);

        bool hasAlerts = list.Count > 0;
        _grid.Visible = hasAlerts;
        _emptyState.Visible = !hasAlerts;
        if (!hasAlerts)
        {
            _drvGrid.Rows.Clear();
            _reasonFeed.Controls.Clear();
        }
    }
}
public class ClerkNotificationsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly DataGridView _grid;
    private readonly RoundedPanel _emptyState;

    public ClerkNotificationsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p, Action<string> navigateTo)
    {
        _dbFactory = dbFactory; _actor = actor;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnClaims = UiFactory.Button("Go to My Claims →", Theme.GetRoleAccent(UserRole.OfficeClerk), Color.Black, 170);
        var btnDismiss = UiFactory.OutlineButton("Mark as Read", p, 125);
        btnClaims.Click += (_, _) => navigateTo("My Claims");
        btnDismiss.Click += async (_, _) =>
        {
            if (_grid is null || _grid.SelectedRows.Count == 0) return;
            int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
            await using var db = _dbFactory();
            try
            {
                await new SmartEngineService(db).DismissAlertAsync(id, _actor.UserID);
                await LoadAsync();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
        };
        bar.Controls.AddRange(new Control[] { btnClaims, btnDismiss });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 48;
        _grid.Columns.Add("Date", "Date");
        _grid.Columns.Add("Msg", "Notification Message");
        _grid.Columns.Add("Status", "Read Status");
        UiFactory.EnableStatusPills(_grid, 3);

        _emptyState = UiFactory.EmptyStateCard(
            p,
            VectorIconKind.Check,
            "You have zero notifications.",
            "Expense-claim updates and manager decisions will appear here as soon as Finance posts them.",
            Theme.GetRoleAccent(UserRole.OfficeClerk));

        Controls.Add(UiFactory.WrapInTableCard(p, "My Expense Claim Updates & Notifications", VectorIconKind.Bell, bar, _grid, _emptyState));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.SystemAlerts.Where(a => a.UserID == _actor.UserID).OrderByDescending(a => a.AlertID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var a in list)
            _grid.Rows.Add(a.AlertID, a.DateCreated.ToString("yyyy-MM-dd HH:mm"), a.Message, a.IsDismissed == "Yes" ? "Read" : "Unread");

        bool hasNotifications = list.Count > 0;
        _grid.Visible = hasNotifications;
        _emptyState.Visible = !hasNotifications;
    }
}



