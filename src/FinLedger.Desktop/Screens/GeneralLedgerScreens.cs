using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using System.Windows.Forms;
using FinLedger.Application.DTOs;
using FinLedger.Application.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Desktop.Screens;

public class ChartOfAccountsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly TreeView _tree;
    private readonly DataGridView _grid;
    private readonly ModernTextBox _txtSearch;
    private readonly FlowLayoutPanel _summaryStrip;
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 250 };

    public ChartOfAccountsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Top Summary Strip (5 Account Type Counters)
        _summaryStrip = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, 10) };

        // 32% Hierarchy Tree Card / 68% Account Grid Card (replaces broken SplitContainer!)
        var cols = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68f));

        var treeCard = UiFactory.Card(p); treeCard.Dock = DockStyle.Fill; treeCard.Margin = new Padding(0, 0, 12, 0); treeCard.Padding = new Padding(16);
        var treeHead = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };
        treeHead.Controls.Add(new IconBadgeControl { Location = new Point(0, 0), Size = new Size(28, 28), IconKind = VectorIconKind.Book, BadgeBg = Color.FromArgb(28, Theme.ElectricBlue), SymbolColor = Theme.ElectricBlue });
        var tl = UiFactory.Label("Account Hierarchy", p, 10.5f, true); tl.Location = new Point(38, 4); treeHead.Controls.Add(tl);

        _tree = new TreeView {
            Dock = DockStyle.Fill, BackColor = p.Surface, ForeColor = p.TextPrimary,
            BorderStyle = BorderStyle.None, ShowLines = false, FullRowSelect = true,
            ShowRootLines = false, ItemHeight = 34, Font = Theme.UiFont(10f),
            HideSelection = false, ImageList = BuildAccountTypeIcons()
        };
        treeCard.Controls.Add(_tree); treeCard.Controls.Add(treeHead);

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        _txtSearch = UiFactory.Input(p, 210); _txtSearch.PlaceholderText = "Search code or name..."; _txtSearch.Margin = new Padding(0, 3, 8, 0);
        _searchTimer.Tick += async (_, _) => { _searchTimer.Stop(); await LoadAsync(); };
        _txtSearch.TextChanged += (_, _) => { _searchTimer.Stop(); _searchTimer.Start(); };
        var btnNew = UiFactory.Button("+ New Account", Theme.ElectricBlue, Color.White, 130);
        var btnEdit = UiFactory.OutlineButton("Edit Selected", p, 118);
        bar.Controls.AddRange(new Control[] { _txtSearch, btnNew, btnEdit });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 48;
        _grid.Columns.Add("Code", "Account Code"); _grid.Columns[1].Width = 105;
        _grid.Columns.Add("Name", "Account Title");
        _grid.Columns.Add("Type", "Type"); _grid.Columns[3].Width = 110;
        _grid.Columns.Add("Status", "Status"); _grid.Columns[4].Width = 100;
        UiFactory.EnableStatusPills(_grid, 3, 4);

        btnNew.Click += async (_, _) => await OpenDialogAsync(null);
        btnEdit.Click += async (_, _) => { if (_grid.SelectedRows.Count > 0) await OpenDialogAsync(Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value)); };

        var gridCard = UiFactory.WrapInTableCard(p, "Chart of Accounts Registry", VectorIconKind.Sliders, bar, _grid);
        cols.Controls.Add(treeCard, 0, 0); cols.Controls.Add(gridCard, 1, 0);

        root.Controls.Add(_summaryStrip, 0, 0);
        root.Controls.Add(cols, 0, 1);
        Controls.Add(root);
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var list = await db.ChartOfAccounts.OrderBy(a => a.AccountCode).ToListAsync();
        var q = _txtSearch.Text.Trim().ToLower();

        _summaryStrip.Controls.Clear();
        foreach (var t in Enum.GetValues<AccountType>())
        {
            var cnt = list.Count(x => x.AccountType == t);
            var chip = UiFactory.Card(_p); chip.Size = new Size(190, 68); chip.Margin = new Padding(0, 0, 10, 0);
            var tint = t is AccountType.Asset or AccountType.Revenue ? Theme.StatusSuccess : t == AccountType.Expense ? Theme.StatusDanger : Theme.StatusWarning;
            chip.Controls.Add(new IconBadgeControl { Location = new Point(14, 16), Size = new Size(34, 34), IconKind = VectorIconKind.Book, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(t.ToString().ToUpperInvariant(), _p, 8f, true, _p.TextSecondary); l1.Location = new Point(58, 14);
            var l2 = UiFactory.Label($"{cnt} Accounts", _p, 11.5f, true); l2.Location = new Point(58, 32);
            chip.Controls.AddRange(new Control[] { l1, l2 });
            _summaryStrip.Controls.Add(chip);
        }

        _grid.Rows.Clear(); _tree.Nodes.Clear();
        foreach (var type in Enum.GetValues<AccountType>())
        {
            var rootNode = _tree.Nodes.Add(type.ToString(), RootLabel(type));
            rootNode.ImageKey = type.ToString();
            rootNode.SelectedImageKey = type.ToString();
            rootNode.NodeFont = Theme.UiFont(10f, true);
            rootNode.ForeColor = AccountTypeTint(type, _p.IsDark);
            foreach (var a in list.Where(x => x.AccountType == type && x.ParentAccountID == null))
            {
                var node = rootNode.Nodes.Add(a.AccountID.ToString(), $"{a.AccountCode} — {a.AccountName}");
                node.ImageKey = type.ToString(); node.SelectedImageKey = type.ToString();
                foreach (var ch in list.Where(x => x.ParentAccountID == a.AccountID))
                {
                    var child = node.Nodes.Add(ch.AccountID.ToString(), $"{ch.AccountCode} — {ch.AccountName}");
                    child.ImageKey = type.ToString(); child.SelectedImageKey = type.ToString();
                }
            }
        }
        _tree.ExpandAll();

        foreach (var a in list.Where(x => q == "" || x.AccountCode.ToLower().Contains(q) || x.AccountName.ToLower().Contains(q)))
            _grid.Rows.Add(a.AccountID, a.AccountCode, a.AccountName, a.AccountType.ToString(), a.Status.ToString());
    }

    private static string RootLabel(AccountType type) => type switch
    {
        AccountType.Asset => "[+ Asset]",
        AccountType.Liability => "[Liability]",
        AccountType.Equity => "[Equity]",
        AccountType.Revenue => "[Revenue]",
        _ => "[Expense]"
    };

    private static Color AccountTypeTint(AccountType type, bool isDark) => type switch
    {
        AccountType.Asset => isDark ? Color.FromArgb(52, 211, 153) : Theme.StatusSuccess,
        AccountType.Liability => isDark ? Color.FromArgb(251, 191, 36) : Theme.StatusWarning,
        AccountType.Equity => isDark ? Color.FromArgb(167, 139, 250) : Theme.ElectricViolet,
        AccountType.Revenue => isDark ? Color.FromArgb(16, 185, 129) : Color.FromArgb(5, 150, 105),
        _ => isDark ? Color.FromArgb(251, 113, 133) : Color.FromArgb(225, 29, 72)
    };

    private static ImageList BuildAccountTypeIcons()
    {
        var list = new ImageList
        {
            ImageSize = new Size(18, 18),
            ColorDepth = ColorDepth.Depth32Bit,
            TransparentColor = Color.Transparent
        };
        foreach (var type in Enum.GetValues<AccountType>())
        {
            var tint = AccountTypeTint(type, true);
            var glyph = type switch
            {
                AccountType.Asset => "+",
                AccountType.Liability => "L",
                AccountType.Equity => "E",
                AccountType.Revenue => "R",
                _ => "X"
            };
            var bmp = new Bitmap(18, 18);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var fill = new SolidBrush(tint);
                g.FillEllipse(fill, 1, 1, 16, 16);
                using var font = Theme.UiFont(6.8f, true);
                TextRenderer.DrawText(g, glyph, font, new Rectangle(0, 0, 18, 18), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            list.Images.Add(type.ToString(), bmp);
        }
        return list;
    }

    private async Task OpenDialogAsync(int? id)
    {
        await using var db = _dbFactory();
        var existing = id.HasValue ? await db.ChartOfAccounts.FirstAsync(x => x.AccountID == id.Value) : null;
        var allAccounts = await db.ChartOfAccounts.Where(a => a.Status == RecordStatus.Active && (!id.HasValue || a.AccountID != id.Value)).OrderBy(a => a.AccountCode).ToListAsync();
        var (dlg, body) = UiFactory.CreateModal(existing is null ? "New GL Account" : $"Edit Account: {existing.AccountCode}", 410, 410, _p, VectorIconKind.Book);
        var txtC = UiFactory.Input(_p, 360); txtC.Location = new Point(2, 28); txtC.Text = existing?.AccountCode ?? "";
        var txtN = UiFactory.Input(_p, 360); txtN.Location = new Point(2, 88); txtN.Text = existing?.AccountName ?? "";
        var cmbT = UiFactory.Combo(_p, 360); cmbT.Location = new Point(2, 148); cmbT.Items.AddRange(Enum.GetNames<AccountType>()); cmbT.SelectedItem = (existing?.AccountType ?? AccountType.Expense).ToString();
        var cmbParent = UiFactory.Combo(_p, 360); cmbParent.Location = new Point(2, 208);
        var parentAccounts = new List<ChartOfAccount>();

        void ReloadParents()
        {
            var type = Enum.TryParse<AccountType>(cmbT.SelectedItem?.ToString(), out var t) ? t : AccountType.Expense;
            parentAccounts = allAccounts.Where(a => a.AccountType == type).ToList();
            cmbParent.Items.Clear();
            cmbParent.Items.Add("(None - Top Level)");
            foreach (var a in parentAccounts) cmbParent.Items.Add($"{a.AccountCode} - {a.AccountName}");
            var idx = existing?.ParentAccountID is int pid ? parentAccounts.FindIndex(a => a.AccountID == pid) : -1;
            cmbParent.SelectedIndex = idx >= 0 ? idx + 1 : 0;
        }
        cmbT.SelectedIndexChanged += (_, _) => ReloadParents();
        ReloadParents();

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 96, 36); btnCancel.Location = new Point(140, 268); btnCancel.Click += (_, _) => dlg.Close();
        var btn = UiFactory.Button("Save Account", Theme.ElectricBlue, Color.White, 120, 36); btn.Location = new Point(244, 268);
        body.Controls.AddRange(new Control[] { Pos(UiFactory.Label("Account Code", _p, 8.5f, false, _p.TextSecondary), 2, 8), txtC, Pos(UiFactory.Label("Account Name", _p, 8.5f, false, _p.TextSecondary), 2, 68), txtN, Pos(UiFactory.Label("Account Type", _p, 8.5f, false, _p.TextSecondary), 2, 128), cmbT, Pos(UiFactory.Label("Parent Account (Optional)", _p, 8.5f, false, _p.TextSecondary), 2, 188), cmbParent, btnCancel, btn });

        btn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtC.Text) || string.IsNullOrWhiteSpace(txtN.Text)) { UiFactory.Error("Code and Name required."); return; }
            var type = Enum.Parse<AccountType>(cmbT.SelectedItem!.ToString()!);
            int? parentId = cmbParent.SelectedIndex > 0 ? parentAccounts[cmbParent.SelectedIndex - 1].AccountID : null;
            try
            {
                var accounts = new ChartOfAccountsService(db);
                if (existing is null)
                {
                    await accounts.CreateAsync(txtC.Text, txtN.Text, type, _actor.UserID, parentId);
                }
                else
                {
                    await accounts.UpdateAsync(existing.AccountID, txtC.Text, txtN.Text, type, _actor.UserID, parentId);
                }
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (InvalidOperationException ex) { UiFactory.Error(ex.Message); }
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }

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

public class TaxCodesView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public TaxCodesView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnNew = UiFactory.Button("+ New Tax Code", Theme.ElectricBlue, Color.White, 148);
        btnNew.IconKind = VectorIconKind.Plus;
        var btnEdit = UiFactory.OutlineButton("Edit / New Version", p, 162);
        btnEdit.IconKind = VectorIconKind.Edit;
        var btnToggle = UiFactory.OutlineButton("Enable / Disable", p, 148);
        btnToggle.IconKind = VectorIconKind.Power;
        bar.Controls.AddRange(new Control[] { btnNew, btnEdit, btnToggle });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("Code", "Tax Code");
        _grid.Columns.Add("Name", "Tax Name");
        _grid.Columns.Add("Type", "Tax Type");
        _grid.Columns.Add("Rate", "Rate %"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Acct", "Posting Account");
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 3, 6);
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await OpenTaxDialogAsync(SelectedId()); };

        btnNew.Click += async (_, _) => await OpenTaxDialogAsync(null);
        btnEdit.Click += async (_, _) => await OpenTaxDialogAsync(SelectedId());
        btnToggle.Click += async (_, _) => await ToggleAsync();

        Controls.Add(UiFactory.WrapInTableCard(p, "Philippine VAT & Withholding Tax Codes", VectorIconKind.Percent, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private int? SelectedId()
    {
        if (_grid.SelectedRows.Count == 0) return null;
        return int.TryParse(_grid.SelectedRows[0].Cells[0].Value?.ToString(), out var id) ? id : null;
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var t in await db.TaxCodes.Include(x => x.Account).OrderBy(x => x.Code).ToListAsync())
            _grid.Rows.Add(t.TaxID, t.Code, t.TaxName, t.TaxType.ToString(), t.Rate.ToString("N2"), t.Account is null ? "-" : $"{t.Account.AccountCode} {t.Account.AccountName}", t.Status.ToString());
    }

    private async Task ToggleAsync()
    {
        if (SelectedId() is not int id)
        {
            UiFactory.Error("Select a tax code to enable or disable.");
            return;
        }

        try
        {
            await using var db = _dbFactory();
            var updated = await new TaxCodesService(db).ToggleStatusAsync(id, _actor.UserID);
            await LoadAsync();
            UiFactory.Info(
                $"{updated.Code} is now {updated.Status.ToString().ToLowerInvariant()}." +
                (updated.Status == RecordStatus.Active
                    ? " It is available for new invoices and bills."
                    : " It stays on historical documents but cannot be selected on new ones."));
        }
        catch (Exception ex)
        {
            UiFactory.Error($"Could not change the tax code status.\n\n{ex.Message}", "Update Failed");
        }
    }

    private async Task OpenTaxDialogAsync(int? editId)
    {
        await using var db = _dbFactory();
        var existing = editId.HasValue
            ? await db.TaxCodes.FirstOrDefaultAsync(t => t.TaxID == editId.Value)
            : null;
        if (editId.HasValue && existing is null)
        {
            await LoadAsync();
            return;
        }

        var accts = await db.ChartOfAccounts.Where(a => a.Status == RecordStatus.Active).OrderBy(a => a.AccountCode).ToListAsync();
        var (dlg, body) = UiFactory.CreateModal(
            existing is null ? "New Tax Code" : $"Edit Tax Code: {existing.Code}",
            410, existing is null ? 390 : 474, _p, VectorIconKind.Percent);
        var txtC = UiFactory.Input(_p, 360); txtC.Location = new Point(2, 28); txtC.Text = existing?.Code ?? "";
        var txtN = UiFactory.Input(_p, 360); txtN.Location = new Point(2, 88); txtN.Text = existing?.TaxName ?? "";
        var cmbT = UiFactory.Combo(_p, 175); cmbT.Location = new Point(2, 148);
        cmbT.Items.AddRange(Enum.GetNames<TaxType>());
        cmbT.SelectedItem = (existing?.TaxType ?? TaxType.OutputVAT).ToString();
        var numR = UiFactory.NumberInput(_p, 174); numR.Location = new Point(188, 148); numR.Value = existing?.Rate ?? 12m;
        var cmbA = UiFactory.Combo(_p, 360); cmbA.Location = new Point(2, 210); cmbA.Items.Add("(None)");
        foreach (var a in accts) cmbA.Items.Add($"{a.AccountCode} {a.AccountName}");
        cmbA.SelectedIndex = existing?.AccountID is int aid
            ? Math.Max(0, accts.FindIndex(a => a.AccountID == aid) + 1)
            : 0;

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 96, 36);
        btnCancel.Click += (_, _) => dlg.Close();
        var btn = UiFactory.Button(existing is null ? "Save Tax Code" : "Save Changes", Theme.ElectricBlue, Color.White, 140, 36);
        btn.Location = new Point(238, existing is null ? 266 : 312);
        btnCancel.Location = new Point(134, existing is null ? 266 : 312);

        var controls = new List<Control>
        {
            Pos(UiFactory.Label("Tax Code", _p, 8.5f, false, _p.TextSecondary), 2, 8), txtC,
            Pos(UiFactory.Label("Tax Name", _p, 8.5f, false, _p.TextSecondary), 2, 68), txtN,
            Pos(UiFactory.Label("Tax Type & Rate %", _p, 8.5f, false, _p.TextSecondary), 2, 128), cmbT, numR,
            Pos(UiFactory.Label("Posting GL Account", _p, 8.5f, false, _p.TextSecondary), 2, 190), cmbA
        };
        if (existing is not null)
        {
            controls.Add(Pos(UiFactory.Label(
                "Changing the rate here affects new documents only. " +
                "Posted invoices and bills keep the rate captured at posting time.",
                _p, 8f, false, _p.TextMuted), 2, 262));
        }
        controls.Add(btnCancel);
        controls.Add(btn);
        body.Controls.AddRange(controls.ToArray());

        btn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtC.Text) || string.IsNullOrWhiteSpace(txtN.Text))
            {
                UiFactory.Error("Code and Name required.");
                return;
            }

            try
            {
                var svc = new TaxCodesService(db);
                var type = Enum.Parse<TaxType>(cmbT.SelectedItem!.ToString()!);
                int? accountId = cmbA.SelectedIndex > 0 ? accts[cmbA.SelectedIndex - 1].AccountID : null;

                if (existing is null)
                {
                    await svc.CreateAsync(txtC.Text, txtN.Text, type, numR.Value, accountId, _actor.UserID);
                }
                else
                {
                    await svc.UpdateAsync(existing.TaxID, txtC.Text, txtN.Text, type, numR.Value, accountId, _actor.UserID);
                }

                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                UiFactory.Error($"Could not save the tax code.\n\n{ex.Message}", "Save Failed");
            }
        };

        if (dlg.ShowDialog() == DialogResult.OK)
        {
            await LoadAsync();
            UiFactory.Info(existing is null
                ? "Tax code created."
                : "Tax code updated. New invoices and bills will use the new rate.");
        }
    }

    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class JournalEntriesView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public JournalEntriesView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnNew = UiFactory.Button("+ New Journal Entry", Theme.ElectricBlue, Color.White, 172);
        var btnEditDraft = UiFactory.OutlineButton("Edit Draft", _p, 126);
        btnEditDraft.IconKind = VectorIconKind.Edit;
        var btnRev = UiFactory.Button("Reverse Posted Entry", Theme.StatusWarning, Color.Black, 180);
        var btnFlag = UiFactory.OutlineButton("Flag Discrepancy", _p, 155);
        btnFlag.IconKind = VectorIconKind.Alert;
        btnFlag.Visible = _actor.Role == UserRole.Auditor;
        btnNew.Visible = _actor.Role != UserRole.Auditor;
        btnEditDraft.Visible = _actor.Role != UserRole.Auditor;
        btnRev.Visible = _actor.Role != UserRole.Auditor;
        bar.Controls.AddRange(new Control[] { btnNew, btnEditDraft, btnRev, btnFlag });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("No", "Entry #");
        _grid.Columns.Add("Date", "Posting Date");
        _grid.Columns.Add("Desc", "Description");
        _grid.Columns.Add("Dr", "Total Debit"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Cr", "Total Credit"); _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 6);

        btnNew.Click += async (_, _) => await OpenJournalDialogAsync(null);
        btnEditDraft.Click += async (_, _) => await EditSelectedDraftAsync();
        btnRev.Click += async (_, _) => await ReverseSelectedAsync();
        btnFlag.Click += async (_, _) =>
        {
            var reference = _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Cells[1].Value?.ToString() : null;
            await DiscrepancyModal.ShowAsync(_p, _dbFactory, _actor, "Journal Entries", reference);
        };

        Controls.Add(UiFactory.WrapInTableCard(p, "General Ledger Journal Entries", VectorIconKind.Book, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var entries = await db.JournalEntries.Include(j => j.Lines).OrderByDescending(j => j.JournalEntryID).ToListAsync();
        var reversedIds = entries.Where(j => j.ReversesEntryID.HasValue && j.Status == EntryStatus.Posted).Select(j => j.ReversesEntryID!.Value).ToHashSet();
        _grid.Rows.Clear();
        foreach (var j in entries)
        {
            var status = reversedIds.Contains(j.JournalEntryID) ? "Posted (Reversed)" : j.Status.ToString();
            _grid.Rows.Add(j.JournalEntryID, j.EntryNumber, j.PostingDate.ToString("yyyy-MM-dd"), j.Description, j.Lines.Sum(l => l.Debit).ToString("N2"), j.Lines.Sum(l => l.Credit).ToString("N2"), status);
        }
    }

    private async Task EditSelectedDraftAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select a journal entry first.");
            return;
        }

        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var entry = await db.JournalEntries.AsNoTracking().FirstOrDefaultAsync(j => j.JournalEntryID == id);
        if (entry is null) { await LoadAsync(); return; }

        if (entry.Status != EntryStatus.Draft)
        {
            UiFactory.Info(
                $"{entry.EntryNumber} is already posted.\n\n" +
                "Posted entries cannot be edited. Use Reverse Posted Entry to correct it.");
            return;
        }

        await OpenJournalDialogAsync(id);
    }

    private async Task OpenJournalDialogAsync(int? draftId)
    {
        await using var db = _dbFactory();
        var accts = await db.ChartOfAccounts.Where(a => a.Status == RecordStatus.Active).OrderBy(a => a.AccountCode).ToListAsync();
        var depts = await db.Departments.Where(d => d.Status == RecordStatus.Active).OrderBy(d => d.DepartmentName).ToListAsync();

        JournalEntry? draft = null;
        if (draftId.HasValue)
        {
            draft = await db.JournalEntries.Include(j => j.Lines)
                .FirstOrDefaultAsync(j => j.JournalEntryID == draftId.Value);
            if (draft is null || draft.Status != EntryStatus.Draft)
            {
                await LoadAsync();
                return;
            }
        }

        var (dlg, body) = UiFactory.CreateModal(
            draft is null ? "New Manual Journal Entry" : $"Edit Draft Journal Entry: {draft.EntryNumber}",
            840, 560, _p, VectorIconKind.Book);
        var dtPost = UiFactory.DateInput(_p, 170); dtPost.Location = new Point(2, 26);
        if (draft is not null) dtPost.Value = draft.PostingDate.ToDateTime(TimeOnly.MinValue);
        var txtDesc = UiFactory.Input(_p, 580); txtDesc.Location = new Point(190, 26);
        txtDesc.Text = draft?.Description ?? "";

        var gridLines = UiFactory.Grid(_p);
        gridLines.Location = new Point(2, 78); gridLines.Size = new Size(786, 310); gridLines.ReadOnly = false; gridLines.AllowUserToAddRows = true;
        gridLines.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        var colAcct = new DataGridViewComboBoxColumn { HeaderText = "Account", Width = 240 };
        foreach (var a in accts) colAcct.Items.Add($"{a.AccountCode} - {a.AccountName}");
        var colDept = new DataGridViewComboBoxColumn { HeaderText = "Department (Opt)", Width = 170 };
        colDept.Items.Add("(None)"); foreach (var d in depts) colDept.Items.Add(d.DepartmentName);
        gridLines.Columns.Add(colAcct); gridLines.Columns.Add(colDept);
        gridLines.Columns.Add("Debit", "Debit"); gridLines.Columns.Add("Credit", "Credit");
        UiFactory.StyleModalGrid(_p, gridLines);

        if (draft is not null)
        {
            foreach (var line in draft.Lines)
            {
                var acct = accts.FirstOrDefault(a => a.AccountID == line.AccountID);
                var accountLabel = acct is null ? "" : $"{acct.AccountCode} - {acct.AccountName}";
                var deptLabel = line.DepartmentID is int deptId
                    ? depts.FirstOrDefault(d => d.DepartmentID == deptId)?.DepartmentName ?? "(None)"
                    : "(None)";
                gridLines.Rows.Add(accountLabel, deptLabel, line.Debit, line.Credit);
            }
        }

        var lblTotals = UiFactory.Label("Debit: ₱0.00  |  Credit: ₱0.00  |  Out of balance", _p, 10f, true, Theme.StatusWarning);
        lblTotals.Location = new Point(2, 404);

        void Recalc()
        {
            decimal dr = 0, cr = 0;
            foreach (DataGridViewRow row in gridLines.Rows)
            {
                if (row.IsNewRow) continue;
                if (decimal.TryParse(row.Cells[2].Value?.ToString(), out var d)) dr += d;
                if (decimal.TryParse(row.Cells[3].Value?.ToString(), out var c)) cr += c;
            }
            bool bal = dr > 0 && dr == cr;
            lblTotals.Text = $"Debit: ₱{dr:N2}  |  Credit: ₱{cr:N2}  |  {(bal ? "Balanced ✓" : "Out of balance")}";
            lblTotals.ForeColor = bal ? Theme.StatusSuccess : Theme.StatusDanger;
        }
        gridLines.CellValueChanged += (_, _) => Recalc();
        Recalc();

        var btnDraft = UiFactory.OutlineButton(draft is null ? "Save Draft" : "Save Draft Changes", _p, 160, 36);
        btnDraft.Location = new Point(490, 442);
        var btnPost = UiFactory.Button(draft is null ? "Post Entry" : "Save & Post", Theme.ElectricBlue, Color.White, 140, 36);
        btnPost.Location = new Point(660, 442);
        body.Controls.AddRange(new Control[] { Pos(UiFactory.Label("Posting Date", _p, 8.5f, false, _p.TextSecondary), 2, 8), dtPost, Pos(UiFactory.Label("Description", _p, 8.5f, false, _p.TextSecondary), 190, 8), txtDesc, gridLines, lblTotals, btnDraft, btnPost });

        List<JournalLineInput> ReadInputs()
        {
            var list = new List<JournalLineInput>();
            foreach (DataGridViewRow row in gridLines.Rows)
            {
                if (row.IsNewRow) continue;

                var rawAccount = row.Cells[0].Value?.ToString();
                decimal.TryParse(row.Cells[2].Value?.ToString(), out var dr);
                decimal.TryParse(row.Cells[3].Value?.ToString(), out var cr);

                if (string.IsNullOrWhiteSpace(rawAccount))
                {
                    if (dr != 0 || cr != 0)
                        throw DomainException.RuleViolation("Every line with an amount needs a GL account. Pick an account from the list.");
                    continue;
                }

                var code = rawAccount.Split(" - ")[0].Trim();
                var acct = accts.FirstOrDefault(a => a.AccountCode == code);
                if (acct is null)
                    throw DomainException.RuleViolation(
                        $"'{rawAccount}' is not a valid GL account. Pick an account from the dropdown list.");

                int? deptId = null;
                if (row.Cells[1].Value is string ds && ds != "(None)")
                {
                    var dept = depts.FirstOrDefault(d => d.DepartmentName == ds);
                    if (dept is null)
                        throw DomainException.RuleViolation(
                            $"'{ds}' is not a valid department. Pick a department from the dropdown list.");
                    deptId = dept.DepartmentID;
                }

                list.Add(new JournalLineInput(acct.AccountID, deptId, dr, cr));
            }
            return list;
        }

        btnDraft.Click += async (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(txtDesc.Text))
                {
                    UiFactory.Error("Enter a description for the journal entry.");
                    return;
                }

                var inputs = ReadInputs();
                if (inputs.Count == 0)
                {
                    UiFactory.Error("Add at least one debit and one credit line.");
                    return;
                }

                var posting = new PostingService(db);
                var pDate = DateOnly.FromDateTime(dtPost.Value);
                if (draft is null)
                    await posting.CreateDraftEntryAsync(pDate, txtDesc.Text, _actor.UserID, inputs);
                else
                    await posting.UpdateDraftEntryAsync(draft.JournalEntryID, pDate, txtDesc.Text, _actor.UserID, inputs);

                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (InvalidOperationException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex) { UiFactory.Error($"Could not save the draft.\n\n{ex.Message}", "Draft Save Failed"); }
        };

        btnPost.Click += async (_, _) =>
        {
            if (!UiFactory.Confirm("Post Journal Entry", "Posted entries cannot be edited or deleted. Post now?")) return;
            try
            {
                var pDate = DateOnly.FromDateTime(dtPost.Value);
                var inputs = ReadInputs();
                var posting = new PostingService(db);

                int entryId;
                if (draft is null)
                {
                    var created = await posting.CreateDraftEntryAsync(pDate, txtDesc.Text, _actor.UserID, inputs);
                    entryId = created.JournalEntryID;
                }
                else
                {
                    await posting.UpdateDraftEntryAsync(draft.JournalEntryID, pDate, txtDesc.Text, _actor.UserID, inputs);
                    entryId = draft.JournalEntryID;
                }

                var (_, pid) = await posting.PostDraftEntryAsync(entryId, _actor.UserID);
                await new SmartEngineService(db).EvaluateAllAsync(pid, pDate);
                dlg.DialogResult = DialogResult.OK; dlg.Close();
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (InvalidOperationException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex) { UiFactory.Error($"Could not post the entry.\n\n{ex.Message}", "Post Failed"); }
        };

        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ReverseSelectedAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        if (!UiFactory.Confirm("Reverse Posted Entry", "Create an opposite reversing journal entry today?")) return;
        try
        {
            await using var db = _dbFactory();
            var pDate = DateOnly.FromDateTime(DateTime.Today);
            var (_, pid) = await new PostingService(db).ReverseEntryAsync(id, pDate, _actor.UserID, "User reversal");
            await new SmartEngineService(db).EvaluateAllAsync(pid, pDate);
            await LoadAsync();
        }
        catch (DomainException ex) { UiFactory.Error(ex.Message); }
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}




