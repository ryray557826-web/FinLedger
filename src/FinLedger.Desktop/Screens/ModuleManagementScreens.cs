using System.Diagnostics;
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

/// <summary>
/// SuperAdmin console for the database-backed module catalog. Built-in modules
/// mirror the compiled registry; custom modules are assembled here at runtime
/// and immediately appear in the sidebar for the roles that were granted access.
/// </summary>
public class ModuleManagerView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly DataGridView _moduleGrid;
    private readonly DataGridView _featureGrid;
    private readonly RoundedPanel _featureEmpty;
    private readonly Label _moduleSummary;
    private readonly Label _featureSummary;
    private readonly Label _lblModules = new() { UseMnemonic = false };
    private readonly Label _lblEnabled = new() { UseMnemonic = false };
    private readonly Label _lblCustom = new() { UseMnemonic = false };
    private readonly Label _lblFeatures = new() { UseMnemonic = false };
    private readonly ModernButton _btnEditModule;
    private readonly ModernButton _btnToggleModule;
    private readonly ModernButton _btnDeleteModule;
    private readonly ModernButton _btnAddFeature;
    private readonly ModernButton _btnEditFeature;
    private readonly ModernButton _btnToggleFeature;
    private readonly ModernButton _btnDeleteFeature;
    private readonly ToolTip _tips = new() { AutoPopDelay = 7000, InitialDelay = 350, ReshowDelay = 120 };
    private readonly Action? _catalogChanged;
    private List<ModuleInfo> _modules = new();

    private static readonly VectorIconKind[] ModuleIconChoices =
    {
        VectorIconKind.Dashboard, VectorIconKind.Users, VectorIconKind.Shield,
        VectorIconKind.Lock, VectorIconKind.Bell, VectorIconKind.Coins,
        VectorIconKind.TrendUp, VectorIconKind.Target, VectorIconKind.Receipt,
        VectorIconKind.Building, VectorIconKind.Calendar, VectorIconKind.Scale,
        VectorIconKind.Chart, VectorIconKind.Check, VectorIconKind.Alert,
        VectorIconKind.Book, VectorIconKind.Document, VectorIconKind.Percent,
        VectorIconKind.Refresh, VectorIconKind.Key, VectorIconKind.Sliders
    };

    private const int DialogWidth = 560;
    private const int DialogFieldWidth = 516;
    private const int DialogGap = 14;

    public ModuleManagerView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p, Action? catalogChanged = null)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p; _catalogChanged = catalogChanged;
        Dock = DockStyle.Fill;
        BackColor = p.Canvas;

        // KPI strip --------------------------------------------------------
        var kpiRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Sliders, "TOTAL MODULES", _lblModules,
            "Built-in and custom", Theme.ElectricBlue, new Padding(0, 0, 10, 10)), 0, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Check, "ENABLED", _lblEnabled,
            "Visible in the sidebar", Theme.StatusSuccess, new Padding(0, 0, 10, 10)), 1, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Plus, "CUSTOM MODULES", _lblCustom,
            "Added at runtime", Theme.ElectricViolet, new Padding(0, 0, 10, 10)), 2, 0);
        kpiRow.Controls.Add(KpiCard(VectorIconKind.Book, "FEATURES", _lblFeatures,
            "Across every module", Theme.StatusWarning, new Padding(0, 0, 0, 10)), 3, 0);

        // Module catalog ---------------------------------------------------
        var moduleBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        moduleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        moduleBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168f));

        var moduleActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0)
        };
        var btnNew = UiFactory.Button("New Module", Theme.ElectricBlue, Color.White, 138, 38);
        btnNew.IconKind = VectorIconKind.Plus;
        btnNew.Margin = new Padding(0, 0, 7, 0);
        btnNew.Click += async (_, _) => await OpenModuleDialogAsync(null);

        _btnEditModule = UiFactory.OutlineButton("Edit Module", p, 124, 38);
        _btnEditModule.IconKind = VectorIconKind.Edit;
        _btnEditModule.Margin = new Padding(0, 0, 7, 0);
        _btnEditModule.Click += async (_, _) => await EditSelectedModuleAsync();

        _btnToggleModule = UiFactory.OutlineButton("Disable", p, 110, 38);
        _btnToggleModule.IconKind = VectorIconKind.Power;
        _btnToggleModule.Margin = new Padding(0, 0, 7, 0);
        _btnToggleModule.Click += async (_, _) => await ToggleSelectedModuleAsync();

        _btnDeleteModule = UiFactory.OutlineButton("Delete", p, 100, 38);
        _btnDeleteModule.IconKind = VectorIconKind.Trash;
        _btnDeleteModule.ForeColor = Theme.StatusDanger;
        _btnDeleteModule.Margin = new Padding(0, 0, 7, 0);
        _btnDeleteModule.Click += async (_, _) => await DeleteSelectedModuleAsync();

        var btnRefresh = UiFactory.OutlineButton("Refresh", p, 108, 38);
        btnRefresh.IconKind = VectorIconKind.Refresh;
        btnRefresh.Margin = new Padding(0, 0, 7, 0);
        btnRefresh.Click += async (_, _) => await LoadAsync();

        var btnTables = UiFactory.OutlineButton("Data Tables", p, 126, 38);
        btnTables.IconKind = VectorIconKind.Book;
        btnTables.Margin = new Padding(0);
        btnTables.Click += async (_, _) => await OpenDataTablesAsync();

        moduleActions.Controls.AddRange(new Control[]
        {
            btnNew, _btnEditModule, _btnToggleModule, _btnDeleteModule, btnTables, btnRefresh
        });

        _moduleSummary = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false,
            AutoEllipsis = true,
            ForeColor = p.TextMuted,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f, true),
            Text = ""
        };
        moduleBar.Controls.Add(moduleActions, 0, 0);
        moduleBar.Controls.Add(_moduleSummary, 1, 0);

        _moduleGrid = BuildModuleGrid();
        var moduleCard = UiFactory.WrapInTableCard(p, "Module Catalog", VectorIconKind.Sliders, moduleBar, _moduleGrid);
        moduleCard.Margin = new Padding(0, 0, 0, 10);

        // Module features --------------------------------------------------
        var featureBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent
        };
        featureBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        featureBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190f));

        var featureActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0)
        };
        _btnAddFeature = UiFactory.Button("Add Feature", Theme.ElectricBlue, Color.White, 134, 38);
        _btnAddFeature.IconKind = VectorIconKind.Plus;
        _btnAddFeature.Margin = new Padding(0, 0, 7, 0);
        _btnAddFeature.Click += async (_, _) => await OpenFeatureDialogAsync(null);

        _btnEditFeature = UiFactory.OutlineButton("Edit Feature", p, 124, 38);
        _btnEditFeature.IconKind = VectorIconKind.Edit;
        _btnEditFeature.Margin = new Padding(0, 0, 7, 0);
        _btnEditFeature.Click += async (_, _) => await EditSelectedFeatureAsync();

        _btnToggleFeature = UiFactory.OutlineButton("Disable", p, 110, 38);
        _btnToggleFeature.IconKind = VectorIconKind.Power;
        _btnToggleFeature.Margin = new Padding(0, 0, 7, 0);
        _btnToggleFeature.Click += async (_, _) => await ToggleSelectedFeatureAsync();

        _btnDeleteFeature = UiFactory.OutlineButton("Delete", p, 100, 38);
        _btnDeleteFeature.IconKind = VectorIconKind.Trash;
        _btnDeleteFeature.ForeColor = Theme.StatusDanger;
        _btnDeleteFeature.Margin = new Padding(0);
        _btnDeleteFeature.Click += async (_, _) => await DeleteSelectedFeatureAsync();

        featureActions.Controls.AddRange(new Control[]
        {
            _btnAddFeature, _btnEditFeature, _btnToggleFeature, _btnDeleteFeature
        });

        _featureSummary = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            UseMnemonic = false,
            AutoEllipsis = true,
            ForeColor = p.TextMuted,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f, true),
            Text = ""
        };
        featureBar.Controls.Add(featureActions, 0, 0);
        featureBar.Controls.Add(_featureSummary, 1, 0);

        _featureEmpty = UiFactory.EmptyStateCard(p, VectorIconKind.Book,
            "No features in this module",
            "Use Add Feature to create a workspace card, an internal screen shortcut or a documentation link.",
            Theme.ElectricBlue);

        _featureGrid = BuildFeatureGrid();
        var featureCard = UiFactory.WrapInTableCard(p, "Module Features", VectorIconKind.Book,
            featureBar, _featureGrid, _featureEmpty);
        featureCard.Margin = Padding.Empty;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 820,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 0, 0, 4)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 126f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
        root.Controls.Add(kpiRow, 0, 0);
        root.Controls.Add(moduleCard, 0, 1);
        root.Controls.Add(featureCard, 0, 2);

        // Keep a comfortable minimum canvas: on short screens the host scrolls
        // instead of compressing cards until their headers clip.
        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            AutoScrollMinSize = new Size(0, 820),
            BackColor = Color.Transparent
        };
        scroll.Controls.Add(root);
        scroll.Resize += (_, _) =>
        {
            if (scroll.ClientSize.Width > 0) root.Width = scroll.ClientSize.Width;
            root.Height = Math.Max(820, scroll.ClientSize.Height);
        };

        Controls.Add(scroll);
        Load += async (_, _) => await LoadAsync();
    }

    private static void Column(
        DataGridView grid, string name, string header, int minWidth, int weight,
        DataGridViewContentAlignment align = DataGridViewContentAlignment.MiddleLeft)
    {
        int index = grid.Columns.Add(name, header);
        var column = grid.Columns[index];
        column.MinimumWidth = minWidth;
        column.FillWeight = weight;
        column.SortMode = DataGridViewColumnSortMode.NotSortable;
        column.DefaultCellStyle.Alignment = align;
        column.HeaderCell.Style.Alignment = align;
    }

    private DataGridView BuildModuleGrid()
    {
        var grid = UiFactory.Grid(_p);
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        Column(grid, "ID", "ID", 48, 24, DataGridViewContentAlignment.MiddleCenter);
        Column(grid, "Name", "Module", 150, 148);
        Column(grid, "Code", "Code", 104, 100);
        Column(grid, "Version", "Version", 68, 56, DataGridViewContentAlignment.MiddleCenter);
        Column(grid, "Roles", "Roles", 140, 132);
        Column(grid, "Licensed", "Licence", 82, 68);
        Column(grid, "Status", "Status", 86, 66);
        Column(grid, "Origin", "Origin", 84, 66);
        Column(grid, "Features", "Features", 76, 62, DataGridViewContentAlignment.MiddleCenter);
        UiFactory.EnableStatusPills(grid, 5, 6, 7);
        grid.SelectionChanged += (_, _) => LoadFeatures();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await EditSelectedModuleAsync();
        };
        return grid;
    }

    private DataGridView BuildFeatureGrid()
    {
        var grid = UiFactory.Grid(_p);
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        Column(grid, "ID", "ID", 48, 24, DataGridViewContentAlignment.MiddleCenter);
        Column(grid, "Title", "Feature", 150, 132);
        Column(grid, "Route", "Route / Link", 170, 148);
        Column(grid, "Owner", "Owner", 104, 88);
        Column(grid, "Status", "Status", 86, 66);
        Column(grid, "Origin", "Origin", 84, 66);
        Column(grid, "Desc", "Description", 200, 168);
        UiFactory.EnableStatusPills(grid, 4, 5);
        grid.SelectionChanged += (_, _) => UpdateActionState();
        grid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0) await EditSelectedFeatureAsync();
        };
        return grid;
    }

    private RoundedPanel KpiCard(
        VectorIconKind icon, string caption, Label value, string note, Color tint, Padding margin)
    {
        var card = UiFactory.Card(_p);
        card.Dock = DockStyle.Fill;
        card.CornerGlowColor = tint;
        card.Margin = margin;

        card.Controls.Add(new IconBadgeControl
        {
            Location = new Point(16, 16),
            Size = new Size(38, 38),
            IconKind = icon,
            BadgeBg = Color.FromArgb(30, tint),
            SymbolColor = tint
        });

        var lblCaption = UiFactory.Label(caption, _p, 8.2f, true, _p.TextMuted);
        lblCaption.Location = new Point(64, 16);

        value.Text = "—";
        value.AutoSize = false;
        value.Size = new Size(200, 30);
        value.ForeColor = _p.TextPrimary;
        value.BackColor = Color.Transparent;
        value.Font = Theme.UiFont(17f, true);
        value.TextAlign = ContentAlignment.MiddleLeft;
        value.Location = new Point(62, 36);

        var lblNote = UiFactory.Label(note, _p, 8.2f, false, _p.TextMuted);
        lblNote.Location = new Point(64, 76);

        card.Controls.AddRange(new Control[] { lblCaption, value, lblNote });
        return card;
    }

    private async Task LoadAsync()
    {
        int keepModule = SelectedModuleId;
        await using var db = _dbFactory();
        _modules = await ModuleCatalogService.GetModulesAsync(db);

        _moduleGrid.Rows.Clear();
        foreach (var m in _modules)
        {
            int index = _moduleGrid.Rows.Add(
                m.ModuleID,
                m.DisplayName,
                m.ModuleCode,
                m.Version,
                string.Join(", ", m.AllowedRoles.Select(ShortRole)),
                m.IsLicensed ? "Licensed" : "Unlicensed",
                m.IsEnabled ? "Enabled" : "Disabled",
                m.IsBuiltIn ? "Built-in" : "Custom",
                m.Features.Count);

            var row = _moduleGrid.Rows[index];
            row.Cells["Name"].ToolTipText = string.IsNullOrWhiteSpace(m.Description)
                ? m.DisplayName
                : m.Description;
            row.Cells["Code"].ToolTipText = m.ModuleCode;
            row.Cells["Roles"].ToolTipText = m.AllowedRoles.Count == 0
                ? "No roles granted"
                : string.Join(", ", m.AllowedRoles);
            row.Cells["Features"].ToolTipText =
                $"{m.Features.Count} feature(s) • {m.Features.Count(f => f.IsEnabled)} active";
        }

        int enabled = _modules.Count(m => m.IsEnabled);
        int custom = _modules.Count(m => !m.IsBuiltIn);
        int features = _modules.Sum(m => m.Features.Count);
        _lblModules.Text = _modules.Count.ToString();
        _lblEnabled.Text = enabled.ToString();
        _lblCustom.Text = custom.ToString();
        _lblFeatures.Text = features.ToString();
        _moduleSummary.Text = $"{_modules.Count} modules";

        if (keepModule > 0)
        {
            foreach (DataGridViewRow row in _moduleGrid.Rows)
            {
                if (Convert.ToInt32(row.Cells[0].Value) == keepModule)
                {
                    row.Selected = true;
                    break;
                }
            }
        }
        if (_moduleGrid.SelectedRows.Count == 0 && _moduleGrid.Rows.Count > 0)
            _moduleGrid.Rows[0].Selected = true;

        LoadFeatures();
        _catalogChanged?.Invoke();
    }

    private void LoadFeatures()
    {
        _featureGrid.Rows.Clear();
        var module = SelectedModule;
        bool hasModule = module is not null;
        _featureEmpty.Visible = hasModule && module!.Features.Count == 0;
        _featureGrid.Visible = !_featureEmpty.Visible;
        _featureSummary.Text = module is null
            ? ""
            : $"{module.Features.Count} features • {module.Features.Count(f => f.IsEnabled)} active";

        if (module is not null)
        {
            foreach (var f in module.Features)
            {
                var link = string.IsNullOrWhiteSpace(f.Route) ? f.ExternalUrl ?? "" : f.Route;
                int index = _featureGrid.Rows.Add(
                    f.FeatureID,
                    f.Title,
                    link,
                    f.Owner ?? "",
                    f.IsEnabled ? "Enabled" : "Disabled",
                    f.IsBuiltIn ? "Built-in" : "Custom",
                    f.Description);

                var row = _featureGrid.Rows[index];
                row.Cells["Route"].ToolTipText = string.IsNullOrWhiteSpace(link)
                    ? "Reference-only feature"
                    : link;
                row.Cells["Desc"].ToolTipText = string.IsNullOrWhiteSpace(f.Description)
                    ? "No description"
                    : f.Description;
            }

            if (_featureGrid.Rows.Count > 0 && _featureGrid.SelectedRows.Count == 0)
                _featureGrid.Rows[0].Selected = true;
        }

        UpdateActionState();
    }

    private int SelectedModuleId =>
        _moduleGrid.SelectedRows.Count > 0 && _moduleGrid.SelectedRows[0].Cells[0].Value is not null
            ? Convert.ToInt32(_moduleGrid.SelectedRows[0].Cells[0].Value)
            : 0;

    private ModuleInfo? SelectedModule =>
        _modules.FirstOrDefault(m => m.ModuleID == SelectedModuleId);

    private int SelectedFeatureId =>
        _featureGrid.SelectedRows.Count > 0 && _featureGrid.SelectedRows[0].Cells[0].Value is not null
            ? Convert.ToInt32(_featureGrid.SelectedRows[0].Cells[0].Value)
            : 0;

    private ModuleFeatureInfo? SelectedFeature =>
        SelectedModule?.Features.FirstOrDefault(f => f.FeatureID == SelectedFeatureId);

    private static bool OwnsModuleManager(ModuleInfo module) =>
        module.Features.Any(f => f.IsBuiltIn && IsModuleManagerRoute(f.Route));

    private static bool IsModuleManagerFeature(ModuleFeatureInfo feature) =>
        feature.IsBuiltIn && IsModuleManagerRoute(feature.Route);

    private static bool IsModuleManagerRoute(string? route) =>
        string.Equals(route, "Module Manager", StringComparison.OrdinalIgnoreCase);

    private void UpdateActionState()
    {
        var module = SelectedModule;
        bool hasModule = module is not null;
        bool moduleManager = module is not null && OwnsModuleManager(module);

        _btnEditModule.Enabled = hasModule;
        _btnToggleModule.Enabled = hasModule && !moduleManager;
        _btnDeleteModule.Enabled = hasModule && module!.IsBuiltIn == false;
        _btnToggleModule.Text = module is null || module.IsEnabled ? "Disable" : "Enable";
        _tips.SetToolTip(_btnToggleModule,
            moduleManager
                ? "The module that owns Module Manager must stay enabled."
                : hasModule
                    ? (module!.IsEnabled ? "Hide this module from the sidebar." : "Make this module available again.")
                    : "Select a module first.");
        _tips.SetToolTip(_btnDeleteModule,
            module is { IsBuiltIn: true }
                ? "Built-in modules cannot be deleted. Disable the module instead."
                : hasModule
                    ? "Delete this custom module and all of its features."
                    : "Select a module first.");

        var feature = SelectedFeature;
        bool hasFeature = feature is not null;
        bool protectedFeature = feature is not null && IsModuleManagerFeature(feature);

        _btnAddFeature.Enabled = hasModule;
        _btnEditFeature.Enabled = hasFeature && feature!.IsBuiltIn == false;
        _btnToggleFeature.Enabled = hasFeature && !protectedFeature;
        _btnDeleteFeature.Enabled = hasFeature && feature!.IsBuiltIn == false;
        _btnToggleFeature.Text = feature is null || feature.IsEnabled ? "Disable" : "Enable";
        _tips.SetToolTip(_btnToggleFeature,
            protectedFeature
                ? "Module Manager must stay enabled so this screen remains reachable."
                : hasFeature
                    ? (feature!.IsEnabled ? "Hide this feature from the workspace." : "Make this feature available again.")
                    : "Select a feature first.");
        _tips.SetToolTip(_btnEditFeature,
            hasFeature && feature!.IsBuiltIn
                ? "Built-in menu items are defined by the application and cannot be edited."
                : hasFeature
                    ? "Edit this custom feature."
                    : "Select a feature first.");
        _tips.SetToolTip(_btnDeleteFeature,
            hasFeature && feature!.IsBuiltIn
                ? "Built-in menu items cannot be deleted. Disable the item instead."
                : hasFeature
                    ? "Delete this custom feature."
                    : "Select a feature first.");
    }

    // ------------------------------------------------------------------
    // Runtime module data tables
    // ------------------------------------------------------------------

    private async Task OpenDataTablesAsync()
    {
        var module = SelectedModule;
        if (module is null)
        {
            UiFactory.Error("Select a module first, then open Data Tables.");
            return;
        }

        await using var db = _dbFactory();
        var (dlg, body) = UiFactory.CreateModal(
            $"Data Tables: {module.DisplayName}", 860, 566, _p, VectorIconKind.Book);

        var hint = UiFactory.Label(
            "Tables created here are additive MOD_ tables. Existing accounting tables and rows are never changed.",
            _p, 8.5f, false, _p.TextMuted);
        hint.AutoSize = false; hint.Size = new Size(800, 22); hint.Location = new Point(2, 2);

        var grid = UiFactory.Grid(_p);
        grid.Location = new Point(2, 30); grid.Size = new Size(800, 414);
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        Column(grid, "Physical", "Physical Table", 190, 150);
        Column(grid, "Display", "Display Name", 150, 120);
        Column(grid, "Columns", "Columns", 70, 44, DataGridViewContentAlignment.MiddleCenter);
        Column(grid, "Linked", "Related Core Table(s)", 150, 120);
        Column(grid, "Created", "Created", 130, 90);
        Column(grid, "By", "Created By", 130, 90);

        var empty = UiFactory.EmptyStateCard(_p, VectorIconKind.Book,
            "No data tables yet",
            "Create a MOD_ table to store records for this module. Choose a core table in the create dialog to add a validated foreign-key relationship.",
            Theme.ElectricBlue);
        empty.Location = new Point(2, 30); empty.Size = new Size(800, 414); empty.Visible = false;

        var btnNew = UiFactory.Button("New Table", Theme.ElectricBlue, Color.White, 150, 38);
        btnNew.IconKind = VectorIconKind.Plus;
        btnNew.Location = new Point(2, 458);
        var btnClose = UiFactory.OutlineButton("Close", _p, 108, 38);
        btnClose.Location = new Point(164, 458);
        btnClose.Click += (_, _) => dlg.Close();

        body.Controls.AddRange(new Control[] { hint, grid, empty, btnNew, btnClose });

        async Task ReloadAsync()
        {
            await using var readDb = _dbFactory();
            var tables = await ModuleDataTableService.GetTablesAsync(readDb, module.ModuleID);
            grid.Rows.Clear();
            foreach (var t in tables)
            {
                int index = grid.Rows.Add(
                    t.TableName, t.DisplayName, t.ColumnCount,
                    string.IsNullOrWhiteSpace(t.LinkedTo) ? "—" : t.LinkedTo,
                    t.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    t.CreatedBy ?? "—");
                grid.Rows[index].Cells["Physical"].ToolTipText = t.TableName;
                grid.Rows[index].Cells["Display"].ToolTipText = t.Description;
            }
            bool none = tables.Count == 0;
            grid.Visible = !none;
            empty.Visible = none;
        }

        btnNew.Click += async (_, _) =>
        {
            await OpenCreateTableAsync(module);
            await ReloadAsync();
        };

        await ReloadAsync();
        dlg.ShowDialog();
    }

    private async Task OpenCreateTableAsync(ModuleInfo module)
    {
        await using var db = _dbFactory();
        var (dlg, body) = UiFactory.CreateModal(
            "New Module Data Table", 820, 596, _p, VectorIconKind.Book);

        var lblName = UiFactory.Label("Table Display Name", _p, 8.5f, false, _p.TextSecondary);
        lblName.Location = new Point(2, 2);
        var txtName = UiFactory.Input(_p, 360);
        txtName.PlaceholderText = "e.g. Warranty Claims";
        txtName.Location = new Point(2, 22);

        var lblDesc = UiFactory.Label("Description", _p, 8.5f, false, _p.TextSecondary);
        lblDesc.Location = new Point(2, 68);
        var txtDesc = UiFactory.Input(_p, 360);
        txtDesc.PlaceholderText = "What the table stores and who uses it";
        txtDesc.Location = new Point(2, 88);

        var lblLink = UiFactory.Label("Relate to Existing Table (optional)", _p, 8.5f, false, _p.TextSecondary);
        lblLink.Location = new Point(404, 2);
        var cmbLink = UiFactory.Combo(_p, 392);
        cmbLink.Location = new Point(404, 22);
        cmbLink.Items.Add("(No relationship)");
        foreach (var t in ModuleDataTableService.LinkableTables) cmbLink.Items.Add(t.ToString());
        cmbLink.SelectedIndex = 0;

        var lblLinkHint = UiFactory.Label(
            "Adds an indexed foreign-key column to the new table; core data stays untouched.",
            _p, 8f, false, _p.TextMuted);
        lblLinkHint.AutoSize = false; lblLinkHint.Size = new Size(392, 34); lblLinkHint.Location = new Point(404, 66);

        var lblPreview = UiFactory.Label("", _p, 8.5f, true, Theme.ElectricBlue);
        lblPreview.Location = new Point(2, 122);

        void UpdatePreview()
        {
            var physical = ModuleDataTableService.PreviewPhysicalName(module.ModuleCode, txtName.Text);
            lblPreview.Text = string.IsNullOrWhiteSpace(txtName.Text)
                ? $"Physical table: {physical}"
                : $"Physical table: {physical}   •   records will be namespaced for {module.DisplayName}";
        }
        txtName.TextChanged += (_, _) => UpdatePreview();
        UpdatePreview();

        var lblCols = UiFactory.Label("Custom Columns", _p, 8.5f, false, _p.TextSecondary);
        lblCols.Location = new Point(2, 150);

        var grid = UiFactory.Grid(_p);
        grid.Location = new Point(2, 170); grid.Size = new Size(794, 308);
        grid.ReadOnly = false;
        grid.AllowUserToAddRows = true;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        var colName = new DataGridViewTextBoxColumn { Name = "ColName", HeaderText = "Column Name", FillWeight = 150 };
        var colType = new DataGridViewComboBoxColumn { Name = "ColType", HeaderText = "Type", FillWeight = 100 };
        foreach (var t in Enum.GetNames<ModuleColumnType>()) colType.Items.Add(t);
        var colLength = new DataGridViewTextBoxColumn { Name = "ColLen", HeaderText = "Max Length", FillWeight = 70 };
        var colReq = new DataGridViewCheckBoxColumn { Name = "ColReq", HeaderText = "Required", FillWeight = 60 };
        grid.Columns.AddRange(colName, colType, colLength, colReq);
        grid.DataError += (_, e) => e.ThrowException = false;
        UiFactory.StyleModalGrid(_p, grid);

        var lblGridHint = UiFactory.Label(
            "Type Text/LongText/Integer/Decimal/Currency/Date/Boolean/Guid. Id and CreatedUtc are added automatically.",
            _p, 8f, false, _p.TextMuted);
        lblGridHint.AutoSize = false; lblGridHint.Size = new Size(794, 20); lblGridHint.Location = new Point(2, 482);

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 110, 38);
        btnCancel.Location = new Point(534, 510);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnCreate = UiFactory.Button("Create Table", Theme.ElectricBlue, Color.White, 150, 38);
        btnCreate.Location = new Point(654, 510);

        btnCreate.Click += async (_, _) =>
        {
            try
            {
                if (string.IsNullOrWhiteSpace(txtName.Text))
                {
                    UiFactory.Error("Enter a display name for the table.");
                    return;
                }

                var drafts = new List<ModuleTableColumnDraft>();
                foreach (DataGridViewRow row in grid.Rows)
                {
                    if (row.IsNewRow) continue;
                    var name = row.Cells["ColName"].Value?.ToString();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var type = Enum.TryParse<ModuleColumnType>(row.Cells["ColType"].Value?.ToString(), out var parsed)
                        ? parsed
                        : ModuleColumnType.Text;
                    int.TryParse(row.Cells["ColLen"].Value?.ToString(), out var length);
                    bool required = row.Cells["ColReq"].Value is true;
                    drafts.Add(new ModuleTableColumnDraft(name, type, length, required));
                }

                if (drafts.Count == 0)
                {
                    UiFactory.Error("Add at least one custom column for the new table.");
                    return;
                }

                var link = cmbLink.SelectedIndex > 0
                    ? ModuleDataTableService.LinkableTables[cmbLink.SelectedIndex - 1]
                    : null;

                var created = await ModuleDataTableService.CreateTableAsync(
                    db, module.ModuleID, _actor.UserID, txtName.Text, txtDesc.Text, drafts, link);

                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
                UiFactory.Info(
                    $"Table {created.TableName} created with {created.ColumnCount} column(s)." +
                    (string.IsNullOrWhiteSpace(created.LinkedTo)
                        ? ""
                        : $"\n\nLinked to {created.LinkedTo}."));
            }
            catch (DomainException ex) { UiFactory.Error(ex.Message); }
            catch (Exception ex)
            {
                DbErrorTranslator.LogError(ex);
                UiFactory.Error($"Could not create the table.\n\n{ex.Message}", "Create Failed");
            }
        };

        body.Controls.AddRange(new Control[]
        {
            lblName, txtName, lblDesc, txtDesc, lblLink, cmbLink, lblLinkHint, lblPreview,
            lblCols, grid, lblGridHint, btnCancel, btnCreate
        });

        dlg.ShowDialog();
    }

    private async Task EditSelectedModuleAsync()
    {
        var module = SelectedModule;
        if (module is null) return;
        await OpenModuleDialogAsync(module);
    }

    private async Task OpenModuleDialogAsync(ModuleInfo? existing)
    {
        bool builtIn = existing?.IsBuiltIn == true;
        var (dlg, body) = UiFactory.CreateModal(
            existing is null ? "Create Custom Module" : $"Module: {existing.DisplayName}",
            DialogWidth, 700, _p, VectorIconKind.Sliders);

        const int FieldW = DialogFieldWidth;
        const int Gap = DialogGap;
        const int HalfW = (FieldW - Gap) / 2;
        const int ThirdW = (FieldW - Gap * 2) / 3;

        // Sequential cursor keeps every row clear of the one above it no matter
        // how tall the wrapped hint grows, so nothing is ever clipped.
        int y = 10;

        var lblName = Field("Module name", 0, y); y += 22;
        var name = UiFactory.Input(_p, FieldW); name.Location = new Point(0, y); y += name.Height + Gap;

        var lblDesc = Field("Description", 0, y); y += 22;
        var desc = UiFactory.TextArea(_p, FieldW, 78); desc.Location = new Point(0, y); y += desc.Height + Gap;

        var lblIcon = Field("Icon", 0, y); var lblVersion = Field("Version", HalfW + Gap, y); y += 22;
        var icon = UiFactory.Combo(_p, HalfW - 52); icon.Location = new Point(0, y);
        foreach (var value in ModuleIconChoices) icon.Items.Add(value.ToString());

        var preview = new IconBadgeControl
        {
            Location = new Point(icon.Width + 12, y),
            Size = new Size(36, 36),
            IconKind = VectorIconKind.Sliders,
            BadgeBg = Color.FromArgb(30, Theme.ElectricBlue),
            SymbolColor = Theme.ElectricBlue
        };
        icon.SelectedIndexChanged += (_, _) =>
        {
            if (Enum.TryParse<VectorIconKind>(icon.SelectedItem?.ToString(), true, out var kind))
            {
                preview.IconKind = kind;
                preview.Invalidate();
            }
        };

        var version = UiFactory.Input(_p, HalfW); version.Location = new Point(HalfW + Gap, y);
        y += Math.Max(icon.Height, version.Height) + Gap;

        var lblSort = Field("Sort order", 0, y);
        var lblLicence = Field("Licence", ThirdW + Gap, y);
        var lblAvail = Field("Availability", (ThirdW + Gap) * 2, y); y += 22;
        var sort = UiFactory.NumberInput(_p, ThirdW); sort.Location = new Point(0, y); sort.DecimalPlaces = 0;
        var licensed = MakeToggle("Licensed", true, ThirdW, 36); licensed.Location = new Point(ThirdW + Gap, y);
        var enabled = MakeToggle("Enabled", true, ThirdW, 36); enabled.Location = new Point((ThirdW + Gap) * 2, y);
        y += 36 + Gap;

        var caption = UiFactory.Label("Roles with access", _p, 9f, true, _p.TextMuted);
        caption.Location = new Point(0, y); y += 22;

        var roles = MakeRoleChips(existing?.AllowedRoles ?? new[] { UserRole.SuperAdmin }, builtIn, FieldW);
        roles.Panel.Location = new Point(0, y);
        y += roles.Panel.Height + Gap;

        var hint = UiFactory.Label(
            builtIn
                ? "Built-in module. Name, icon, version and code come from the application. You can tune the description, order, licence and availability. The module that owns Module Manager must stay enabled."
                : "Custom modules appear in the sidebar as soon as you save. Grant at least one role so the workspace is reachable.",
            _p, 8.8f, false, _p.TextMuted);
        hint.MaximumSize = new Size(FieldW, 0);
        hint.Location = new Point(0, y);
        y += Math.Max(18, WrappedHeight(hint, FieldW)) + Gap + 6;

        var divider = new Panel
        {
            Location = new Point(0, y),
            Size = new Size(FieldW, 1),
            BackColor = _p.Border
        };
        y += 13;

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 110, 38);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnSave = UiFactory.Button(
            existing is null ? "Create Module" : "Save Changes",
            Theme.ElectricBlue, Color.White, 148, 38);
        btnSave.IconKind = VectorIconKind.Check;
        btnSave.Location = new Point(FieldW - btnSave.Width, y);
        btnCancel.Location = new Point(btnSave.Left - 12 - btnCancel.Width, y);
        y += 38;

        // Grow the dialog to exactly fit the measured content so the action row
        // never collides with a wrapped hint or the window edge.
        dlg.Height = y + 102;

        body.Controls.AddRange(new Control[]
        {
            lblName, name, lblDesc, desc,
            lblIcon, lblVersion, icon, preview, version,
            lblSort, lblLicence, lblAvail, sort, licensed, enabled,
            caption, roles.Panel, hint, divider, btnCancel, btnSave
        });

        if (existing is not null)
        {
            name.Text = existing.DisplayName;
            desc.Text = existing.Description;
            icon.SelectedItem = existing.Icon;
            if (icon.SelectedItem is null &&
                Enum.TryParse<VectorIconKind>(existing.Icon, true, out var storedIcon))
            {
                preview.IconKind = storedIcon;
            }
            version.Text = existing.Version;
            sort.Value = existing.SortOrder;
            licensed.Tag = existing.IsLicensed;
            enabled.Tag = existing.IsEnabled;
        }
        else
        {
            name.PlaceholderText = "e.g. Inventory & Warehouse";
            desc.PlaceholderText = "Short purpose shown in the module catalog";
            icon.SelectedIndex = ModuleIconChoices.Length - 1;
            version.Text = "1.0.0";
            sort.Value = (_modules.Count == 0 ? 0 : _modules.Max(m => m.SortOrder)) + 10;
        }
        PaintToggle(licensed);
        PaintToggle(enabled);

        name.ReadOnly = builtIn;
        version.ReadOnly = builtIn;

        btnSave.Click += async (_, _) =>
        {
            if (!btnSave.Enabled) return;
            btnSave.Enabled = false;
            try
            {
                await using var db = _dbFactory();
                var selectedRoles = roles.Selected;
                if (existing is null)
                {
                    await ModuleCatalogService.CreateCustomModuleAsync(
                        db, _actor.UserID,
                        name.Text, desc.Text,
                        icon.SelectedItem?.ToString() ?? nameof(VectorIconKind.Sliders),
                        version.Text, selectedRoles,
                        licensed.Tag is true, enabled.Tag is true,
                        (int)sort.Value);
                }
                else
                {
                    await ModuleCatalogService.UpdateModuleAsync(
                        db, existing.ModuleID, _actor.UserID,
                        name.Text, desc.Text,
                        icon.SelectedItem?.ToString() ?? existing.Icon,
                        version.Text, selectedRoles,
                        licensed.Tag is true, enabled.Tag is true,
                        (int)sort.Value);
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                UiFactory.Error(ex.Message);
                btnSave.Enabled = true;
            }
        };

        dlg.AcceptButton = btnSave;
        dlg.CancelButton = btnCancel;
        if (builtIn) enabled.Enabled = false;

        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ToggleSelectedModuleAsync()
    {
        var module = SelectedModule;
        if (module is null) return;

        try
        {
            await using var db = _dbFactory();
            await ModuleCatalogService.SetModuleEnabledAsync(
                db, module.ModuleID, !module.IsEnabled, _actor.UserID);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            UiFactory.Error(ex.Message);
        }
    }

    private async Task DeleteSelectedModuleAsync()
    {
        var module = SelectedModule;
        if (module is null) return;
        if (module.IsBuiltIn)
        {
            UiFactory.Info("Built-in modules cannot be deleted. Disable the module instead.");
            return;
        }
        if (!UiFactory.Confirm("Delete Module", $"Delete '{module.DisplayName}' and all of its features? This cannot be undone."))
            return;

        try
        {
            await using var db = _dbFactory();
            await ModuleCatalogService.DeleteCustomModuleAsync(db, module.ModuleID, _actor.UserID);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            UiFactory.Error(ex.Message);
        }
    }

    private async Task EditSelectedFeatureAsync()
    {
        var feature = SelectedFeature;
        if (feature is null) return;
        if (feature.IsBuiltIn)
        {
            UiFactory.Info("Built-in menu items are defined by the application. Disable the item instead of editing it.");
            return;
        }
        await OpenFeatureDialogAsync(feature);
    }

    private async Task OpenFeatureDialogAsync(ModuleFeatureInfo? existing)
    {
        var module = SelectedModule;
        if (module is null) return;

        var (dlg, body) = UiFactory.CreateModal(
            existing is null ? $"Add Feature to {module.DisplayName}" : $"Feature: {existing.Title}",
            DialogWidth, 700, _p, VectorIconKind.Book);

        const int FieldW = DialogFieldWidth;
        const int Gap = DialogGap;
        const int HalfW = (FieldW - Gap) / 2;

        int y = 10;

        var lblTitle = Field("Feature title", 0, y); y += 22;
        var title = UiFactory.Input(_p, FieldW); title.Location = new Point(0, y); y += title.Height + Gap;

        var lblDesc = Field("Description", 0, y); y += 22;
        var desc = UiFactory.TextArea(_p, FieldW, 78); desc.Location = new Point(0, y); y += desc.Height + Gap;

        var lblRoute = Field("Internal route (optional)", 0, y); y += 22;
        var route = UiFactory.Input(_p, FieldW); route.Location = new Point(0, y); y += route.Height + Gap;

        var lblUrl = Field("External link (optional)", 0, y); y += 22;
        var url = UiFactory.Input(_p, FieldW); url.Location = new Point(0, y); y += url.Height + Gap;

        var lblOwner = Field("Owner / team", 0, y);
        var lblSort = Field("Sort order", HalfW + Gap, y); y += 22;
        var owner = UiFactory.Input(_p, HalfW); owner.Location = new Point(0, y);
        var sort = UiFactory.NumberInput(_p, HalfW); sort.Location = new Point(HalfW + Gap, y); sort.DecimalPlaces = 0;
        y += Math.Max(owner.Height, sort.Height) + Gap;

        var lblAvail = Field("Availability", 0, y); y += 22;
        var enabled = MakeToggle("Enabled", true, 148, 36); enabled.Location = new Point(0, y);
        y += 36 + Gap;

        var hint = UiFactory.Label(
            "Route opens a built-in screen (for example Financial Statements). Link opens an external http(s) page. Leave both blank for a reference-only feature.",
            _p, 8.8f, false, _p.TextMuted);
        hint.MaximumSize = new Size(FieldW, 0);
        hint.Location = new Point(0, y);
        y += Math.Max(18, WrappedHeight(hint, FieldW)) + Gap + 6;

        var divider = new Panel
        {
            Location = new Point(0, y),
            Size = new Size(FieldW, 1),
            BackColor = _p.Border
        };
        y += 13;

        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 110, 38);
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnSave = UiFactory.Button(
            existing is null ? "Add Feature" : "Save Feature",
            Theme.ElectricBlue, Color.White, 148, 38);
        btnSave.IconKind = VectorIconKind.Check;
        btnSave.Location = new Point(FieldW - btnSave.Width, y);
        btnCancel.Location = new Point(btnSave.Left - 12 - btnCancel.Width, y);
        y += 38;

        dlg.Height = y + 102;

        body.Controls.AddRange(new Control[]
        {
            lblTitle, title, lblDesc, desc,
            lblRoute, route, lblUrl, url,
            lblOwner, lblSort, owner, sort,
            lblAvail, enabled,
            hint, divider, btnCancel, btnSave
        });

        route.PlaceholderText = "e.g. Financial Statements";
        url.PlaceholderText = "https://";
        if (existing is not null)
        {
            title.Text = existing.Title;
            desc.Text = existing.Description;
            route.Text = existing.Route ?? "";
            url.Text = existing.ExternalUrl ?? "";
            owner.Text = existing.Owner ?? "";
            sort.Value = existing.SortOrder;
            enabled.Tag = existing.IsEnabled;
        }
        else
        {
            title.PlaceholderText = "e.g. Stock Count Sheet";
            desc.PlaceholderText = "What the team uses this feature for";
            owner.PlaceholderText = "e.g. Warehouse team";
            sort.Value = module.Features.Count == 0 ? 10 : module.Features.Max(f => f.SortOrder) + 10;
        }
        PaintToggle(enabled);

        btnSave.Click += async (_, _) =>
        {
            if (!btnSave.Enabled) return;
            btnSave.Enabled = false;
            try
            {
                await using var db = _dbFactory();
                if (existing is null)
                {
                    await ModuleCatalogService.AddFeatureAsync(
                        db, module.ModuleID, _actor.UserID,
                        title.Text, desc.Text, route.Text, url.Text, owner.Text,
                        (int)sort.Value, enabled.Tag is true);
                }
                else
                {
                    await ModuleCatalogService.UpdateFeatureAsync(
                        db, existing.FeatureID, _actor.UserID,
                        title.Text, desc.Text, route.Text, url.Text, owner.Text,
                        (int)sort.Value, enabled.Tag is true);
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                UiFactory.Error(ex.Message);
                btnSave.Enabled = true;
            }
        };

        dlg.AcceptButton = btnSave;
        dlg.CancelButton = btnCancel;

        if (dlg.ShowDialog() == DialogResult.OK) await LoadAsync();
    }

    private async Task ToggleSelectedFeatureAsync()
    {
        var feature = SelectedFeature;
        if (feature is null) return;

        try
        {
            await using var db = _dbFactory();
            await ModuleCatalogService.SetFeatureEnabledAsync(
                db, feature.FeatureID, !feature.IsEnabled, _actor.UserID);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            UiFactory.Error(ex.Message);
        }
    }

    private async Task DeleteSelectedFeatureAsync()
    {
        var feature = SelectedFeature;
        if (feature is null) return;
        if (feature.IsBuiltIn)
        {
            UiFactory.Info("Built-in menu items cannot be deleted. Disable the item instead.");
            return;
        }
        if (!UiFactory.Confirm("Delete Feature", $"Delete the feature '{feature.Title}'?"))
            return;

        try
        {
            await using var db = _dbFactory();
            await ModuleCatalogService.DeleteFeatureAsync(db, feature.FeatureID, _actor.UserID);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            UiFactory.Error(ex.Message);
        }
    }

    private Label Field(string text, int x, int y)
    {
        var label = UiFactory.Label(text, _p, 9f, true, _p.TextMuted);
        label.Location = new Point(x, y);
        return label;
    }

    /// <summary>
    /// Deterministic wrapped-label height so dialogs can reserve the exact space
    /// a variable-length hint needs instead of guessing with fixed offsets.
    /// </summary>
    private static int WrappedHeight(Label label, int width) =>
        TextRenderer.MeasureText(
            label.Text, label.Font, new Size(width, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 2;

    private ModernButton MakeToggle(string text, bool on, int width, int height)
    {
        var button = new ModernButton
        {
            Text = text,
            Size = new Size(width, height),
            Radius = 9,
            Font = Theme.UiFont(9.5f, true),
            Tag = on
        };
        button.Click += (_, _) =>
        {
            button.Tag = button.Tag is not true;
            PaintToggle(button);
        };
        return button;
    }

    private void PaintToggle(ModernButton button)
    {
        bool on = button.Tag is true;
        button.FillColor = on ? Theme.ElectricBlue : _p.Elevated;
        button.HoverColor = on
            ? ControlPaint.Light(Theme.ElectricBlue, 0.14f)
            : (_p.IsDark ? Color.FromArgb(36, 48, 74) : Color.FromArgb(226, 232, 240));
        button.BorderColor = on ? null : _p.Border;
        button.ForeColor = on ? Color.White : _p.TextPrimary;
        button.Text = button.Text.Replace(" ✓", "", StringComparison.Ordinal) + (on ? " ✓" : "");
        button.Invalidate();
    }

    private sealed class RoleChipSelector
    {
        public FlowLayoutPanel Panel { get; }
        public List<UserRole> Selected { get; } = new();

        public RoleChipSelector(int width, int height)
        {
            Panel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Color.Transparent,
                Width = width,
                Height = height
            };
        }
    }

    private RoleChipSelector MakeRoleChips(IReadOnlyCollection<UserRole> initial, bool readOnly, int availableWidth)
    {
        var roles = Enum.GetValues<UserRole>();
        const int Gap = 7;
        const int ChipHeight = 33;
        const int RowGap = 6;
        int columns = availableWidth >= 420 ? 3 : 2;
        int chipWidth = Math.Max(96, (availableWidth - columns * Gap) / columns);
        int rows = (roles.Length + columns - 1) / columns;

        var selector = new RoleChipSelector(
            availableWidth, rows * (ChipHeight + RowGap) + 2);

        foreach (var role in roles)
        {
            bool on = initial.Contains(role);
            if (on) selector.Selected.Add(role);

            var chip = new ModernButton
            {
                Text = ShortRole(role),
                Size = new Size(chipWidth, ChipHeight),
                Margin = new Padding(0, 0, Gap, RowGap),
                Radius = 8,
                Font = Theme.UiFont(8.8f, true),
                Enabled = !readOnly,
                Tag = on
            };
            void Paint()
            {
                bool active = chip.Tag is true;
                chip.FillColor = active ? Theme.BrandNavy : _p.Elevated;
                chip.HoverColor = active
                    ? Color.FromArgb(42, 74, 130)
                    : (_p.IsDark ? Color.FromArgb(36, 48, 74) : Color.FromArgb(226, 232, 240));
                chip.BorderColor = active ? Theme.ElectricBlue : _p.Border;
                chip.ForeColor = active ? Color.White : _p.TextPrimary;
                chip.Invalidate();
            }
            chip.Click += (_, _) =>
            {
                chip.Tag = chip.Tag is not true;
                if (chip.Tag is true)
                {
                    if (!selector.Selected.Contains(role)) selector.Selected.Add(role);
                }
                else
                {
                    selector.Selected.Remove(role);
                }
                Paint();
            };
            Paint();
            selector.Panel.Controls.Add(chip);
        }
        return selector;
    }

    private static string ShortRole(UserRole role) => role switch
    {
        UserRole.FinanceManager => "Finance Mgr",
        UserRole.OfficeClerk => "Office Clerk",
        UserRole.SuperAdmin => "SuperAdmin",
        _ => role.ToString()
    };
}

/// <summary>
/// Generic workspace rendered for custom modules. It lists the features the
/// SuperAdmin assembled and can jump to a built-in screen or an external link.
/// </summary>
public class CustomModuleView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly Palette _p;
    private readonly string _moduleName;
    private readonly Action<string> _navigate;
    private readonly FlowLayoutPanel _cards;

    public CustomModuleView(
        Func<FinLedgerDbContext> dbFactory,
        User actor,
        Palette p,
        string moduleName,
        Action<string> navigate)
    {
        _dbFactory = dbFactory; _p = p; _moduleName = moduleName; _navigate = navigate;
        Dock = DockStyle.Fill;
        BackColor = p.Canvas;

        _cards = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = true,
            BackColor = Color.Transparent,
            Padding = new Padding(4)
        };

        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        host.Controls.Add(_cards);
        Controls.Add(host);

        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _cards.Controls.Clear();

        await using var db = _dbFactory();
        var module = await ModuleCatalogService.GetModuleByDisplayNameAsync(db, _moduleName);
        if (module is null)
        {
            var missing = UiFactory.EmptyStateCard(
                _p, VectorIconKind.Alert, "Module not available",
                "This workspace is not present in the module catalog. Ask a SuperAdmin to review Module Manager.");
            missing.Width = 780;
            missing.Height = 260;
            _cards.Controls.Add(missing);
            return;
        }

        var banner = BuildBanner(module);
        _cards.Controls.Add(banner);

        var features = module.Features.Where(f => f.IsEnabled).ToList();
        if (features.Count == 0)
        {
            var empty = UiFactory.EmptyStateCard(
                _p, VectorIconKind.Document, $"{module.DisplayName} has no active features",
                "A SuperAdmin can add feature cards, internal route shortcuts or documentation links from Module Manager.");
            empty.Width = 900;
            empty.Height = 220;
            _cards.Controls.Add(empty);
            return;
        }

        foreach (var feature in features)
            _cards.Controls.Add(BuildFeatureCard(feature));
    }

    private Control BuildBanner(ModuleInfo module)
    {
        var card = UiFactory.Card(_p);
        card.Width = 1160;
        card.Height = 128;
        card.Margin = new Padding(4, 4, 4, 14);
        card.CornerGlowColor = Theme.GetRoleAccent(UserRole.SuperAdmin);
        card.Padding = new Padding(22, 20, 22, 18);

        var badge = new IconBadgeControl
        {
            IconKind = Enum.TryParse<VectorIconKind>(module.Icon, true, out var icon) ? icon : VectorIconKind.Sliders,
            Size = new Size(46, 46),
            BadgeBg = Color.FromArgb(28, Theme.ElectricBlue),
            SymbolColor = Theme.ElectricBlue,
            Location = new Point(20, 22)
        };
        var heading = UiFactory.Label(module.DisplayName, _p, 15f, true);
        heading.AutoSize = false;
        heading.AutoEllipsis = true;
        heading.Size = new Size(1020, 30);
        heading.Location = new Point(82, 18);
        var version = UiFactory.Label($"Custom module • v{module.Version}", _p, 9f, false, _p.TextMuted);
        version.Location = new Point(82, 50);
        var description = UiFactory.Label(
            string.IsNullOrWhiteSpace(module.Description)
                ? "Workspace assembled by the System Administrator."
                : module.Description,
            _p, 10f, false, _p.TextSecondary);
        description.MaximumSize = new Size(1020, 40);
        description.Location = new Point(82, 76);

        card.Controls.AddRange(new Control[] { badge, heading, version, description });
        return card;
    }

    private Control BuildFeatureCard(ModuleFeatureInfo feature)
    {
        var card = UiFactory.Card(_p);
        card.Width = 316;
        card.Height = 178;
        card.Margin = new Padding(4, 4, 12, 12);
        card.Padding = new Padding(18, 16, 18, 14);
        card.CornerGlowColor = Theme.ElectricBlue;

        var title = UiFactory.Label(feature.Title, _p, 11f, true);
        title.Location = new Point(18, 16);
        title.MaximumSize = new Size(280, 0);

        var owner = UiFactory.Label(
            string.IsNullOrWhiteSpace(feature.Owner) ? "Unassigned" : feature.Owner,
            _p, 8.5f, false, _p.TextMuted);
        owner.AutoSize = false;
        owner.AutoEllipsis = true;
        owner.Size = new Size(280, 22);
        owner.Location = new Point(18, 48);

        var description = UiFactory.Label(
            string.IsNullOrWhiteSpace(feature.Description) ? "No description provided." : feature.Description,
            _p, 9.5f, false, _p.TextSecondary);
        description.MaximumSize = new Size(280, 54);
        description.Location = new Point(18, 72);

        card.Controls.AddRange(new Control[] { title, owner, description });

        if (!string.IsNullOrWhiteSpace(feature.Route))
        {
            var open = UiFactory.Button("Open Screen", Theme.ElectricBlue, Color.White, 138, 34);
            open.Location = new Point(18, 128);
            open.Click += (_, _) => _navigate(feature.Route);
            card.Controls.Add(open);
        }
        else if (!string.IsNullOrWhiteSpace(feature.ExternalUrl))
        {
            var open = UiFactory.OutlineButton("Open Link", _p, 128, 34);
            open.Location = new Point(18, 128);
            open.Click += (_, _) => OpenExternal(feature.ExternalUrl);
            card.Controls.Add(open);
        }

        return card;
    }

    private void OpenExternal(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            UiFactory.Error($"Could not open the link. {ex.Message}");
        }
    }
}
