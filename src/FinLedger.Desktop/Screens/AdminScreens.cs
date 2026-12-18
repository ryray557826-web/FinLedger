using System.Drawing;
using System.Text.Json;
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

public class UsersRolesView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;
    private readonly ModernTextBox _txtSearch;
    private readonly System.Windows.Forms.Timer _searchTimer = new() { Interval = 250 };

    public UsersRolesView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        _txtSearch = UiFactory.Input(p, 240); _txtSearch.PlaceholderText = "Search name or username..."; _txtSearch.Margin = new Padding(0, 3, 10, 0);
        _searchTimer.Tick += async (_, _) => { _searchTimer.Stop(); await LoadAsync(); };
        _txtSearch.TextChanged += (_, _) => { _searchTimer.Stop(); _searchTimer.Start(); };
        var btnNew = UiFactory.Button("+ New User", Theme.ElectricBlue, Color.White, 120);
        btnNew.IconKind = VectorIconKind.Users;
        var btnEdit = UiFactory.OutlineButton("Edit / Role", p, 120);
        btnEdit.IconKind = VectorIconKind.Sliders;
        var btnToggle = UiFactory.OutlineButton("Active / Inactive", p, 130);
        btnToggle.IconKind = VectorIconKind.Check;
        var btnUnlock = UiFactory.OutlineButton("Unlock Account", p, 130);
        btnUnlock.IconKind = VectorIconKind.Key;

        btnNew.Click += async (_, _) => await OpenDialogAsync(null);
        btnEdit.Click += async (_, _) => { if (SelectedId() is int id) await OpenDialogAsync(id); };
        btnToggle.Click += async (_, _) => await ToggleStatusAsync();
        btnUnlock.Click += async (_, _) => await UnlockAsync();
        bar.Controls.AddRange(new Control[] { _txtSearch, btnNew, btnEdit, btnToggle, btnUnlock });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("EmployeeID", "Employee ID"); _grid.Columns[0].Width = 96;
        _grid.Columns.Add("UserName", "Username");
        _grid.Columns.Add("FullName", "Full Name");
        _grid.Columns.Add("Email", "Email");
        _grid.Columns.Add("Role", "Role");
        _grid.Columns.Add("Dept", "Department");
        _grid.Columns.Add("Status", "Status");
        _grid.Columns.Add("Lock", "Lock Status");
        UiFactory.EnableStatusPills(_grid, 6, 7);

        Controls.Add(UiFactory.WrapInTableCard(p, "Directory & Role Assignments", VectorIconKind.Users, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private int? SelectedId()
    {
        if (_grid.SelectedRows.Count == 0) return null;
        var raw = _grid.SelectedRows[0].Cells[0].Value?.ToString() ?? string.Empty;
        raw = raw.Replace("EMP-", string.Empty, StringComparison.OrdinalIgnoreCase);
        return int.TryParse(raw, out var id) ? id : null;
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var q = _txtSearch.Text.Trim().ToLower();
        var list = await db.Users.Include(u => u.Department).OrderBy(u => u.UserID).ToListAsync();
        _grid.Rows.Clear();
        foreach (var u in list.Where(u => q == "" || u.UserName.ToLower().Contains(q) || u.FullName.ToLower().Contains(q)))
        {
            var locked = LockStatusText(u);
            _grid.Rows.Add(Theme.FormatEmployeeId(u.UserID), u.UserName, u.FullName, u.Email, u.Role.ToString(), u.Department?.DepartmentName ?? "-", u.Status.ToString(), locked);
        }
    }

    private async Task OpenDialogAsync(int? editId)
    {
        await using var db = _dbFactory();
        var depts = await db.Departments.Where(d => d.Status == RecordStatus.Active).OrderBy(d => d.DepartmentName).ToListAsync();
        var existing = editId.HasValue ? await db.Users.FirstOrDefaultAsync(u => u.UserID == editId.Value) : null;

        var (dlg, body) = UiFactory.CreateModal(existing is null ? "Create New User" : $"Edit User: {existing.UserName}", 430, 500, _p, VectorIconKind.Users);
        var txtU = UiFactory.Input(_p, 380); txtU.Location = new Point(2, 26); txtU.Text = existing?.UserName ?? ""; txtU.ReadOnly = existing != null;
        var txtF = UiFactory.Input(_p, 380); txtF.Location = new Point(2, 86); txtF.Text = existing?.FullName ?? "";
        var txtE = UiFactory.Input(_p, 380); txtE.Location = new Point(2, 146); txtE.Text = existing?.Email ?? "";
        var cmbR = UiFactory.Combo(_p, 380); cmbR.Location = new Point(2, 206); cmbR.Items.AddRange(Enum.GetNames<UserRole>()); cmbR.SelectedItem = (existing?.Role ?? UserRole.OfficeClerk).ToString();
        var cmbD = UiFactory.Combo(_p, 380); cmbD.Location = new Point(2, 266);
        cmbD.Items.Add("(None)"); foreach (var d in depts) cmbD.Items.Add($"{d.DepartmentID}: {d.DepartmentName}");
        cmbD.SelectedIndex = existing?.DepartmentID is int did ? Math.Max(0, depts.FindIndex(d => d.DepartmentID == did) + 1) : 0;
        var txtP = UiFactory.Input(_p, 380); txtP.Location = new Point(2, 326); txtP.UseSystemPasswordChar = true;
        txtP.PlaceholderText = existing is null ? "Initial password (required)" : "Leave blank to keep password";

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 100, 36); btnCancel.Location = new Point(156, 378);
        btnCancel.Click += (_, _) => dlg.Close();
        var btnSave = UiFactory.Button("Save User", Theme.ElectricBlue, Color.White, 120, 36); btnSave.Location = new Point(264, 378);

        body.Controls.AddRange(new Control[] {
            Pos(UiFactory.Label("Username", _p, 8.5f, false, _p.TextSecondary), 2, 6), txtU,
            Pos(UiFactory.Label("Full Name", _p, 8.5f, false, _p.TextSecondary), 2, 66), txtF,
            Pos(UiFactory.Label("Email", _p, 8.5f, false, _p.TextSecondary), 2, 126), txtE,
            Pos(UiFactory.Label("Role", _p, 8.5f, false, _p.TextSecondary), 2, 186), cmbR,
            Pos(UiFactory.Label("Department", _p, 8.5f, false, _p.TextSecondary), 2, 246), cmbD,
            Pos(UiFactory.Label("Password", _p, 8.5f, false, _p.TextSecondary), 2, 306), txtP, btnCancel, btnSave
        });

        btnSave.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtU.Text) || string.IsNullOrWhiteSpace(txtF.Text) || (existing is null && string.IsNullOrWhiteSpace(txtP.Text)))
            { UiFactory.Error("Username, Full Name, and Password are required."); return; }

            var role = Enum.Parse<UserRole>(cmbR.SelectedItem!.ToString()!);
            int? deptId = cmbD.SelectedIndex > 0 ? depts[cmbD.SelectedIndex - 1].DepartmentID : null;

            var users = new UsersAdminService(db);
            if (existing is null)
            {
                await users.CreateAsync(
                    txtU.Text, txtF.Text, txtE.Text, role, deptId, txtP.Text, _actor.UserID);
            }
            else
            {
                await users.UpdateAsync(
                    existing.UserID, txtF.Text, txtE.Text, role, deptId,
                    string.IsNullOrWhiteSpace(txtP.Text) ? null : txtP.Text, _actor.UserID);
            }
            dlg.DialogResult = DialogResult.OK; dlg.Close();
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ToggleStatusAsync()
    {
        if (SelectedId() is not int id || id == _actor.UserID) { UiFactory.Error("Select another user to toggle status."); return; }
        await using var db = _dbFactory();
        await new UsersAdminService(db).ToggleStatusAsync(id, _actor.UserID);
        await LoadAsync();
    }

    private async Task UnlockAsync()
    {
        if (SelectedId() is not int id)
        {
            UiFactory.Error("Select a user in the grid first, then choose Unlock Account.");
            return;
        }

        await using var db = _dbFactory();
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserID == id);
        if (user is null)
        {
            UiFactory.Error("That user no longer exists. Refresh the list and try again.");
            return;
        }

        var isLocked = user.LockedUntil.HasValue && user.LockedUntil > DateTime.UtcNow;
        if (!isLocked && user.FailedAttempts == 0)
        {
            UiFactory.Info(
                $"{user.UserName} is not locked.\n\n" +
                "Accounts are locked automatically after 5 failed sign-in attempts. " +
                "There is nothing to unlock for this user.");
            return;
        }

        var detail = isLocked
            ? $"{user.UserName} is locked out until {user.LockedUntil!.Value.ToLocalTime():MMM d, yyyy h:mm tt} " +
              $"({user.FailedAttempts} failed attempt{(user.FailedAttempts == 1 ? "" : "s")})."
            : $"{user.UserName} has {user.FailedAttempts} failed attempt" +
              $"{(user.FailedAttempts == 1 ? "" : "s")} recorded but is not currently locked.";

        if (!UiFactory.Confirm(
                "Unlock Account",
                $"{detail}\n\nUnlocking clears the failed attempts and lets the user sign in again. Continue?"))
            return;

        try
        {
            var users = new UsersAdminService(db);
            var unlocked = await users.UnlockAsync(id, _actor.UserID);
            await LoadAsync();

            if (unlocked)
                UiFactory.Info($"{user.UserName} was unlocked and can sign in again.");
            else
                UiFactory.Info($"{user.UserName} was already unlocked. The grid has been refreshed.");
        }
        catch (Exception ex)
        {
            UiFactory.Error($"Could not unlock {user.UserName}.\n\n{ex.Message}", "Unlock Failed");
        }
    }

    private static string LockStatusText(User u)
    {
        var now = DateTime.UtcNow;
        if (u.LockedUntil.HasValue && u.LockedUntil > now)
            return $"Locked until {u.LockedUntil.Value.ToLocalTime():MMM d h:mm tt} ({u.FailedAttempts})";
        if (u.FailedAttempts > 0)
            return $"{u.FailedAttempts} failed attempt{(u.FailedAttempts == 1 ? "" : "s")}";
        return "OK";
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

public class DepartmentsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public DepartmentsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnNew = UiFactory.Button("+ New Department", Theme.ElectricBlue, Color.White, 150);
        var btnEdit = UiFactory.OutlineButton("Edit Selected", p, 120);
        var btnToggle = UiFactory.OutlineButton("Toggle Active", p, 120);
        bar.Controls.AddRange(new Control[] { btnNew, btnEdit, btnToggle });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("Code", "Department Code");
        _grid.Columns.Add("Name", "Department Name");
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 3);

        btnNew.Click += async (_, _) => await OpenDialogAsync(null);
        btnEdit.Click += async (_, _) => { if (_grid.SelectedRows.Count > 0) await OpenDialogAsync(Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value)); };
        btnToggle.Click += async (_, _) => await ToggleAsync();

        Controls.Add(UiFactory.WrapInTableCard(p, "Organizational Cost Centers", VectorIconKind.Building, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var d in await db.Departments.OrderBy(x => x.DepartmentCode).ToListAsync())
            _grid.Rows.Add(d.DepartmentID, d.DepartmentCode, d.DepartmentName, d.Status.ToString());
    }

    private async Task OpenDialogAsync(int? id)
    {
        await using var db = _dbFactory();
        var existing = id.HasValue ? await db.Departments.FirstAsync(x => x.DepartmentID == id.Value) : null;
        var (dlg, body) = UiFactory.CreateModal(existing is null ? "New Department" : "Edit Department", 400, 270, _p, VectorIconKind.Building);
        var txtC = UiFactory.Input(_p, 350); txtC.Location = new Point(2, 28); txtC.Text = existing?.DepartmentCode ?? "";
        var txtN = UiFactory.Input(_p, 350); txtN.Location = new Point(2, 88); txtN.Text = existing?.DepartmentName ?? "";
        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 96, 36); btnCancel.Location = new Point(146, 142); btnCancel.Click += (_, _) => dlg.Close();
        var btnS = UiFactory.Button("Save", Theme.ElectricBlue, Color.White, 102, 36); btnS.Location = new Point(250, 142);
        body.Controls.AddRange(new Control[] { Pos(UiFactory.Label("Department Code", _p, 8.5f, false, _p.TextSecondary), 2, 8), txtC, Pos(UiFactory.Label("Department Name", _p, 8.5f, false, _p.TextSecondary), 2, 68), txtN, btnCancel, btnS });
        btnS.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txtC.Text) || string.IsNullOrWhiteSpace(txtN.Text)) { UiFactory.Error("Code and Name are required."); return; }
            var departments = new DepartmentsService(db);
            if (existing is null)
            {
                await departments.CreateAsync(txtC.Text, txtN.Text, _actor.UserID);
            }
            else
            {
                await departments.UpdateAsync(existing.DepartmentID, txtC.Text, txtN.Text, _actor.UserID);
            }
            dlg.DialogResult = DialogResult.OK; dlg.Close();
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ToggleAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        await new DepartmentsService(db).ToggleStatusAsync(id, _actor.UserID);
        await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class FiscalPeriodsView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public FiscalPeriodsView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnNew = UiFactory.Button("+ New Quarter", Theme.ElectricBlue, Color.White, 130);
        var btnLock = UiFactory.Button("Lock / Re-Open Period", Theme.StatusWarning, Color.Black, 175);
        bar.Controls.AddRange(new Control[] { btnNew, btnLock });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("Name", "Period Name");
        _grid.Columns.Add("Start", "Start Date");
        _grid.Columns.Add("End", "End Date");
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 4);

        btnNew.Click += async (_, _) => await NewPeriodAsync();
        btnLock.Click += async (_, _) => await ToggleLockAsync();
        Controls.Add(UiFactory.WrapInTableCard(p, "Quarterly Fiscal Period Controls", VectorIconKind.Calendar, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var fp in await db.FiscalPeriods.OrderBy(x => x.StartDate).ToListAsync())
            _grid.Rows.Add(fp.PeriodID, fp.PeriodName, fp.StartDate.ToString("yyyy-MM-dd"), fp.EndDate.ToString("yyyy-MM-dd"), fp.Status.ToString());
    }

    private async Task NewPeriodAsync()
    {
        var (dlg, body) = UiFactory.CreateModal("New Fiscal Quarter", 390, 320, _p, VectorIconKind.Calendar);
        var txtN = UiFactory.Input(_p, 340); txtN.Location = new Point(2, 28); txtN.PlaceholderText = "e.g. Q2 2027";
        var dtS = UiFactory.DateInput(_p, 340); dtS.Location = new Point(2, 88);
        var dtE = UiFactory.DateInput(_p, 340); dtE.Location = new Point(2, 148);
        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 96, 36); btnCancel.Location = new Point(134, 198); btnCancel.Click += (_, _) => dlg.Close();
        var btnS = UiFactory.Button("Create", Theme.ElectricBlue, Color.White, 104, 36); btnS.Location = new Point(238, 198);
        body.Controls.AddRange(new Control[] { Pos(UiFactory.Label("Period Name", _p, 8.5f, false, _p.TextSecondary), 2, 8), txtN, Pos(UiFactory.Label("Start Date", _p, 8.5f, false, _p.TextSecondary), 2, 68), dtS, Pos(UiFactory.Label("End Date", _p, 8.5f, false, _p.TextSecondary), 2, 128), dtE, btnCancel, btnS });
        btnS.Click += async (_, _) =>
        {
            var s = DateOnly.FromDateTime(dtS.Value); var e = DateOnly.FromDateTime(dtE.Value);
            if (string.IsNullOrWhiteSpace(txtN.Text) || s >= e) { UiFactory.Error("Provide period name and ensure Start < End."); return; }
            await using var db = _dbFactory();
            await new FiscalPeriodService(db).CreateAsync(txtN.Text, s, e, _actor.UserID);
            dlg.DialogResult = DialogResult.OK; dlg.Close();
        };
        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ToggleLockAsync()
    {
        if (_grid.SelectedRows.Count == 0) return;
        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var fp = await db.FiscalPeriods.FirstAsync(x => x.PeriodID == id);
        var target = fp.Status == FiscalPeriodStatus.Open ? FiscalPeriodStatus.Locked : FiscalPeriodStatus.Open;
        if (!UiFactory.Confirm("Confirm Fiscal Period Change", $"Set {fp.PeriodName} to {target}?")) return;
        await new FiscalPeriodService(db).ToggleLockAsync(id, _actor.UserID);
        await LoadAsync();
    }
    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}

public class AuditTrailView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly DataGridView _grid;
    private readonly DataGridView _diffGrid;
    private readonly ModernTextBox _txtSearch;
    private readonly ModernSelect _cmbAction;
    private readonly Label _lblDiffTitle;

    public AuditTrailView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        _txtSearch = UiFactory.Input(p, 220); _txtSearch.PlaceholderText = "Filter entity or user..."; _txtSearch.Margin = new Padding(0, 3, 8, 0);
        _cmbAction = UiFactory.Combo(p, 150); _cmbAction.Margin = new Padding(0, 3, 8, 0);
        _cmbAction.Items.Add("All Actions"); _cmbAction.Items.AddRange(Enum.GetNames<AuditActionType>()); _cmbAction.SelectedIndex = 0;
        var btnGo = UiFactory.Button("Filter", Theme.ElectricBlue, Color.White, 90);
        var btnPdf = UiFactory.OutlineButton("Export PDF", p, 115);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 115);
        btnGo.Click += async (_, _) => await LoadAsync();
        bar.Controls.AddRange(new Control[] { _txtSearch, _cmbAction, btnGo, btnPdf, btnXls });

        var mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 60f));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 40f));

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "Log #"); _grid.Columns[0].Width = 65;
        _grid.Columns.Add("Date", "Date (UTC)");
        _grid.Columns.Add("User", "Actor");
        _grid.Columns.Add("Entity", "Table / Entity");
        _grid.Columns.Add("EntityID", "Record ID");
        _grid.Columns.Add("Action", "Action");
        _grid.Columns.Add("OldRaw", "OldRaw"); _grid.Columns[6].Visible = false;
        _grid.Columns.Add("NewRaw", "NewRaw"); _grid.Columns[7].Visible = false;
        UiFactory.EnableStatusPills(_grid, 5);

        var topCard = UiFactory.WrapInTableCard(p, "Immutable System Audit Log", VectorIconKind.Shield, bar, _grid);
        topCard.Margin = new Padding(0, 0, 0, 12);

        // Formalized Bottom Diff Inspector Card (Structured Field | Before | After Grid!)
        var diffCard = UiFactory.Card(p);
        diffCard.Dock = DockStyle.Fill;
        diffCard.Padding = new Padding(18, 16, 18, 16);
        var dHead = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.Transparent };
        var dBadge = new IconBadgeControl { Location = new Point(0, 0), Size = new Size(30, 30), IconKind = VectorIconKind.Document, BadgeBg = Color.FromArgb(28, Theme.ElectricViolet), SymbolColor = Theme.ElectricViolet };
        _lblDiffTitle = UiFactory.Label("Change Details — Select an audit event above", p, 10.5f, true); _lblDiffTitle.Location = new Point(40, 5);
        dHead.Controls.AddRange(new Control[] { dBadge, _lblDiffTitle });

        _diffGrid = UiFactory.Grid(p);
        _diffGrid.Dock = DockStyle.Fill;
        _diffGrid.Columns.Add("Field", "Field / Property");
        _diffGrid.Columns.Add("Before", "Before (OldValues)");
        _diffGrid.Columns.Add("After", "After (NewValues)");

        diffCard.Controls.Add(_diffGrid);
        diffCard.Controls.Add(dHead);

        _grid.SelectionChanged += (_, _) => PopulateStructuredDiff();
        btnPdf.Click += (_, _) => Export(true);
        btnXls.Click += (_, _) => Export(false);

        mainLayout.Controls.Add(topCard, 0, 0);
        mainLayout.Controls.Add(diffCard, 0, 1);
        Controls.Add(mainLayout);
        Load += async (_, _) => await LoadAsync();
    }

    private void PopulateStructuredDiff()
    {
        if (_grid.SelectedRows.Count == 0) return;
        var r = _grid.SelectedRows[0];
        _lblDiffTitle.Text = $"Change Details — {r.Cells[3].Value} #{r.Cells[4].Value} ({r.Cells[5].Value} by {r.Cells[2].Value})";
        _diffGrid.Rows.Clear();

        var oldDict = ParseFlat(r.Cells[6].Value?.ToString());
        var newDict = ParseFlat(r.Cells[7].Value?.ToString());
        var keys = oldDict.Keys.Union(newDict.Keys).ToList();
        if (keys.Count == 0)
        {
            _diffGrid.Rows.Add("Payload", "(None)", "(None)");
            return;
        }
        foreach (var k in keys)
            _diffGrid.Rows.Add(k, oldDict.GetValueOrDefault(k, "-"), newDict.GetValueOrDefault(k, "-"));
    }

    private static Dictionary<string, string> ParseFlat(string? raw)
    {
        var dict = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(raw) || raw == "-") return dict;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                    dict[prop.Name] = prop.Value.ToString();
                return dict;
            }
        }
        catch { }
        dict["Value"] = raw;
        return dict;
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        var s = _txtSearch.Text.Trim().ToLower();
        var act = _cmbAction.SelectedIndex > 0 ? _cmbAction.SelectedItem!.ToString() : null;
        var logs = await db.AuditLogs.Include(a => a.User).OrderByDescending(a => a.LogID).Take(300).ToListAsync();
        _grid.Rows.Clear();
        foreach (var l in logs.Where(l => (act == null || l.ActionType.ToString() == act) && (s == "" || l.EntityName.ToLower().Contains(s) || l.User.UserName.ToLower().Contains(s))))
            _grid.Rows.Add(l.LogID, l.DateRecorded.ToString("yyyy-MM-dd HH:mm:ss"), l.User.UserName, l.EntityName, l.EntityID, l.ActionType.ToString(), l.OldValues ?? "", l.NewValues ?? "");
    }

    private void Export(bool pdf)
    {
        using var sfd = new SaveFileDialog { Filter = pdf ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = $"Audit_Trail.{(pdf ? "pdf" : "xlsx")}" };
        if (sfd.ShowDialog() != DialogResult.OK) return;
        var headers = new[] { "LogID", "Date (UTC)", "User", "Entity", "Record ID", "Action" };
        var rows = _grid.Rows.Cast<DataGridViewRow>().Select(r => Enumerable.Range(0, 6).Select(i => r.Cells[i].Value?.ToString() ?? "").ToArray()).ToList();
        if (pdf) ExportService.ExportToPdf(sfd.FileName, "System Audit Trail", _actor, headers, rows);
        else ExportService.ExportToExcel(sfd.FileName, "System Audit Trail", _actor, headers, rows);
        UiFactory.Info("Audit Trail exported.");
    }
}

public class AlertRulesView : UserControl
{
    private static readonly (AlertRuleKind Kind, string Label)[] RuleKinds =
    {
        (AlertRuleKind.BudgetWarning, "Budget warning (approaching limit)"),
        (AlertRuleKind.BudgetExceeded, "Budget exceeded"),
        (AlertRuleKind.CostSurgeQoQ, "Quarter-over-quarter cost surge"),
        (AlertRuleKind.PredictedOverrun, "Predicted next-quarter overrun")
    };

    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _grid;

    public AlertRulesView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill; BackColor = p.Canvas;

        var bar = new FlowLayoutPanel { BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        var btnNew = UiFactory.Button("+ New Rule", Theme.ElectricBlue, Color.White, 130);
        btnNew.IconKind = VectorIconKind.Plus;
        var btnEdit = UiFactory.OutlineButton("Edit Rule", p, 118);
        btnEdit.IconKind = VectorIconKind.Edit;
        var btnToggle = UiFactory.OutlineButton("Enable / Disable", p, 148);
        btnToggle.IconKind = VectorIconKind.Power;

        btnNew.Click += async (_, _) => await NewRuleAsync();
        btnEdit.Click += async (_, _) => await EditRuleAsync();
        btnToggle.Click += async (_, _) => await ToggleRuleAsync();
        bar.Controls.AddRange(new Control[] { btnNew, btnEdit, btnToggle });

        _grid = UiFactory.Grid(p);
        _grid.Columns.Add("ID", "ID"); _grid.Columns[0].Width = 52;
        _grid.Columns.Add("Code", "Rule Code");
        _grid.Columns.Add("Name", "Rule Name");
        _grid.Columns.Add("Kind", "Metric");
        _grid.Columns.Add("Thresh", "Threshold (%)"); _grid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        _grid.Columns.Add("Sev", "Severity");
        _grid.Columns.Add("Role", "Target Role");
        _grid.Columns.Add("Status", "Status");
        UiFactory.EnableStatusPills(_grid, 5, 7);
        _grid.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0) await EditRuleAsync(); };

        Controls.Add(UiFactory.WrapInTableCard(p, "Smart Engine Alert Rules & Thresholds", VectorIconKind.Bell, bar, _grid));
        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        await using var db = _dbFactory();
        _grid.Rows.Clear();
        foreach (var r in await db.AlertRules.OrderBy(x => x.RuleID).ToListAsync())
        {
            var kind = RuleKinds.FirstOrDefault(k => k.Kind == r.RuleKind).Label ?? r.RuleKind.ToString();
            _grid.Rows.Add(r.RuleID, r.RuleCode, r.RuleName, kind, r.ThresholdValue.ToString("N2"),
                r.Severity.ToString(), r.TargetRole, r.Status.ToString());
        }
    }

    private async Task NewRuleAsync()
    {
        await using var db = _dbFactory();
        var (dlg, body) = UiFactory.CreateModal("New Alert Rule & Threshold", 480, 566, _p, VectorIconKind.Bell);

        var txtCode = UiFactory.Input(_p, 412); txtCode.Location = new Point(2, 28);
        txtCode.PlaceholderText = "e.g. BUDGET_WARNING_70";
        var txtName = UiFactory.Input(_p, 412); txtName.Location = new Point(2, 94);
        txtName.PlaceholderText = "e.g. Budget Early Warning (70%)";
        var cmbKind = UiFactory.Combo(_p, 412); cmbKind.Location = new Point(2, 160);
        foreach (var k in RuleKinds) cmbKind.Items.Add(k.Label);
        cmbKind.SelectedIndex = 0;
        var num = UiFactory.NumberInput(_p, 412); num.Location = new Point(2, 226); num.Value = 80m;
        var cmbSev = UiFactory.Combo(_p, 412); cmbSev.Location = new Point(2, 292);
        cmbSev.Items.AddRange(Enum.GetNames<AlertSeverity>()); cmbSev.SelectedItem = nameof(AlertSeverity.Warning);
        var cmbRole = UiFactory.Combo(_p, 412); cmbRole.Location = new Point(2, 358);
        cmbRole.Items.AddRange(Enum.GetNames<UserRole>()); cmbRole.SelectedItem = nameof(UserRole.FinanceManager);

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 110, 38); btnCancel.Location = new Point(170, 414);
        btnCancel.Click += (_, _) => dlg.Close();
        var btnSave = UiFactory.Button("Create Rule", Theme.ElectricBlue, Color.White, 140, 38); btnSave.Location = new Point(290, 414);

        body.Controls.AddRange(new Control[]
        {
            Pos(UiFactory.Label("Rule Code (unique, uppercase)", _p, 8.5f, false, _p.TextSecondary), 2, 4), txtCode,
            Pos(UiFactory.Label("Rule Name", _p, 8.5f, false, _p.TextSecondary), 2, 70), txtName,
            Pos(UiFactory.Label("Smart-engine metric", _p, 8.5f, false, _p.TextSecondary), 2, 136), cmbKind,
            Pos(UiFactory.Label("Threshold (%)", _p, 8.5f, false, _p.TextSecondary), 2, 202), num,
            Pos(UiFactory.Label("Severity", _p, 8.5f, false, _p.TextSecondary), 2, 268), cmbSev,
            Pos(UiFactory.Label("Send alerts to role", _p, 8.5f, false, _p.TextSecondary), 2, 334), cmbRole,
            btnCancel, btnSave
        });

        btnSave.Click += async (_, _) =>
        {
            try
            {
                var kind = RuleKinds[Math.Max(0, cmbKind.SelectedIndex)].Kind;
                var severity = Enum.Parse<AlertSeverity>(cmbSev.SelectedItem!.ToString()!);
                await new SmartEngineService(db).CreateAlertRuleAsync(
                    txtCode.Text, txtName.Text, kind, num.Value, severity,
                    cmbRole.SelectedItem!.ToString()!, _actor.UserID);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
            catch (Exception ex)
            {
                UiFactory.Error($"Could not create the alert rule.\n\n{ex.Message}", "Create Failed");
            }
        };

        if (dlg.ShowDialog() == DialogResult.OK)
        {
            await LoadAsync();
            UiFactory.Info("New alert rule created. The smart engine will evaluate it on the next run.");
        }
    }

    private async Task EditRuleAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select an alert rule first.");
            return;
        }

        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var rule = await db.AlertRules.FirstOrDefaultAsync(x => x.RuleID == id);
        if (rule is null) { await LoadAsync(); return; }

        var (dlg, body) = UiFactory.CreateModal($"Configure {rule.RuleCode}", 480, 510, _p, VectorIconKind.Bell);
        var kindLabel = UiFactory.Label(
            RuleKinds.FirstOrDefault(k => k.Kind == rule.RuleKind).Label ?? rule.RuleKind.ToString(),
            _p, 9f, true);
        var txtName = UiFactory.Input(_p, 412); txtName.Location = new Point(2, 28); txtName.Text = rule.RuleName;
        var num = UiFactory.NumberInput(_p, 412); num.Location = new Point(2, 100); num.Value = rule.ThresholdValue;
        var cmbSev = UiFactory.Combo(_p, 412); cmbSev.Location = new Point(2, 172);
        cmbSev.Items.AddRange(Enum.GetNames<AlertSeverity>()); cmbSev.SelectedItem = rule.Severity.ToString();
        var cmbRole = UiFactory.Combo(_p, 412); cmbRole.Location = new Point(2, 244);
        cmbRole.Items.AddRange(Enum.GetNames<UserRole>()); cmbRole.SelectedItem = rule.TargetRole;
        var cmbStatus = UiFactory.Combo(_p, 412); cmbStatus.Location = new Point(2, 316);
        cmbStatus.Items.AddRange(Enum.GetNames<RecordStatus>()); cmbStatus.SelectedItem = rule.Status.ToString();

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 110, 38); btnCancel.Location = new Point(170, 366);
        btnCancel.Click += (_, _) => dlg.Close();
        var btnSave = UiFactory.Button("Save Rule", Theme.ElectricBlue, Color.White, 140, 38); btnSave.Location = new Point(290, 366);
        btnSave.Click += async (_, _) =>
        {
            try
            {
                var severity = Enum.Parse<AlertSeverity>(cmbSev.SelectedItem!.ToString()!);
                var status = Enum.Parse<RecordStatus>(cmbStatus.SelectedItem!.ToString()!);
                await new SmartEngineService(db).UpdateAlertRuleAsync(
                    id, txtName.Text, num.Value, severity, cmbRole.SelectedItem!.ToString()!,
                    status, _actor.UserID);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (DomainException ex)
            {
                UiFactory.Error(ex.Message);
            }
            catch (Exception ex)
            {
                UiFactory.Error($"Could not save the alert rule.\n\n{ex.Message}", "Save Failed");
            }
        };

        body.Controls.AddRange(new Control[]
        {
            Pos(UiFactory.Label("Metric", _p, 8.5f, false, _p.TextSecondary), 2, 0), Pos(kindLabel, 2, 18),
            Pos(UiFactory.Label("Rule Name", _p, 8.5f, false, _p.TextSecondary), 2, 46), Pos(txtName, 2, 64),
            Pos(UiFactory.Label("Threshold (%)", _p, 8.5f, false, _p.TextSecondary), 2, 110), num,
            Pos(UiFactory.Label("Severity", _p, 8.5f, false, _p.TextSecondary), 2, 174), cmbSev,
            Pos(UiFactory.Label("Send alerts to role", _p, 8.5f, false, _p.TextSecondary), 2, 238), cmbRole,
            Pos(UiFactory.Label("Status", _p, 8.5f, false, _p.TextSecondary), 2, 302), cmbStatus,
            btnCancel, btnSave
        });

        if (dlg.ShowDialog() == DialogResult.OK)
        {
            await LoadAsync();
            UiFactory.Info("Alert rule updated.");
        }
    }

    private async Task ToggleRuleAsync()
    {
        if (_grid.SelectedRows.Count == 0)
        {
            UiFactory.Error("Select an alert rule to enable or disable.");
            return;
        }

        int id = Convert.ToInt32(_grid.SelectedRows[0].Cells[0].Value);
        await using var db = _dbFactory();
        var rule = await db.AlertRules.FirstOrDefaultAsync(x => x.RuleID == id);
        if (rule is null) { await LoadAsync(); return; }

        var next = rule.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;
        try
        {
            await new SmartEngineService(db).UpdateAlertRuleAsync(
                id, rule.RuleName, rule.ThresholdValue, rule.Severity, rule.TargetRole, next, _actor.UserID);
            await LoadAsync();
            UiFactory.Info($"{rule.RuleCode} is now {next.ToString().ToLowerInvariant()}.");
        }
        catch (Exception ex)
        {
            UiFactory.Error($"Could not change the rule status.\n\n{ex.Message}", "Update Failed");
        }
    }

    private static Control Pos(Control c, int x, int y) { c.Location = new Point(x, y); return c; }
}



