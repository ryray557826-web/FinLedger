using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using FinLedger.Application.Services;
using FinLedger.Desktop.Screens;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Forms;

public class MainShellForm : Form
{
    private readonly User _user;
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly DashboardDataService _dashSvc;
    private bool _isDark;
    private bool _collapsed;
    private string _activeScreen = "Dashboard";
    private DashboardSnapshot? _snap;

    private readonly Panel _sidebarHost = new();
    private readonly RoundedPanel _sidebarCard = new() { Dock = DockStyle.Fill, Radius = 20 };
    private readonly Panel _mainHost = new();
    private readonly RoundedPanel _headerCard = new() { Dock = DockStyle.Top, Height = 68, Radius = 16 };
    private readonly Panel _readOnlyBanner = new();
    private readonly Panel _content = new();
    private readonly TextBox _txtNavSearch = new();
    private readonly Label _lblPeriod = new() { UseMnemonic = false };
    private readonly ModernButton _btnTheme = new() { Size = new Size(158, 34), Radius = 10 };
    private readonly ModernButton _btnBell = new() { Size = new Size(146, 34), Radius = 10 };
    private readonly ModernButton _btnRefresh = new() { Text = "Refresh", Size = new Size(118, 34), Radius = 10 };
    private readonly ModernButton _btnSummary = new() { Size = new Size(178, 34), Radius = 10 };
    private readonly ModernButton _btnCloudSync = new() { Text = "Cloud Sync", Size = new Size(146, 34), Radius = 10 };
    private readonly ModernButton _btnSignOut = new() { Text = "Sign Out", IconKind = VectorIconKind.Lock, Dock = DockStyle.Fill, Radius = 10 };
    private readonly ModernButton _btnCollapse = new() { Text = "«", Size = new Size(28, 28), Radius = 8, Location = new Point(190, 20) };
    private readonly Label _lblWorkspace = new() { UseMnemonic = false };
    private readonly Label _lblSubWelcome = new() { UseMnemonic = false };
    private readonly Label _lblBrandText = new() { UseMnemonic = false };
    private readonly List<SidebarNavButton> _navButtons = new();
    private readonly List<SidebarSectionLabel> _navSectionLabels = new();
    private readonly FlowLayoutPanel _navPanel = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(10, 6, 10, 6),
        BackColor = Color.Transparent
    };

    public bool SignedOut { get; private set; }

    public MainShellForm(User user, Func<FinLedgerDbContext> dbFactory, DashboardDataService dashSvc, bool demoMode = false)
    {
        _user = user; _dbFactory = dbFactory; _dashSvc = dashSvc;
        _isDark = user.ThemePreference != "light";
        Text = $"FinLedger — {Theme.GetWorkspaceName(user.Role)}";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1280, 760);
        DoubleBuffered = true;
        Font = Theme.UiFont(10f);
        KeyPreview = true;
        KeyDown += OnShellKeyDown;
        BuildShell();
        Shown += async (_, _) => await RefreshDashboardAsync();
    }

    private void BuildShell()
    {
        // Floating Rounded Sidebar (Image 2 & 3 style)
        _sidebarHost.Dock = DockStyle.Left;
        _sidebarHost.Width = 264;
        _sidebarHost.Padding = new Padding(14, 14, 6, 14);

        var brandBar = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Color.Transparent };
        var icon = new LogoControl { IconOnly = true, Size = new Size(34, 34), Location = new Point(16, 17) };
        _lblBrandText.Text = "FinLedger"; _lblBrandText.Font = Theme.UiFont(14.5f, true); _lblBrandText.AutoSize = true; _lblBrandText.Location = new Point(58, 21);
        _btnCollapse.Click += (_, _) =>
        {
            _collapsed = !_collapsed;
            _sidebarHost.Width = _collapsed ? 88 : 264;
            _lblBrandText.Visible = !_collapsed;
            _txtNavSearch.Parent!.Visible = !_collapsed;
            _btnCollapse.Text = _collapsed ? "»" : "«";
            foreach (var b in _navButtons) { b.Collapsed = _collapsed; b.Width = _collapsed ? 52 : 216; b.Invalidate(); }
            foreach (var s in _navSectionLabels) s.Visible = !_collapsed && _txtNavSearch.Text.Trim() == "";
        };
        brandBar.Resize += (_, _) =>
        {
            if (_collapsed)
            {
                icon.Location = new Point((brandBar.Width - icon.Width) / 2, 10);
                _btnCollapse.Location = new Point((brandBar.Width - _btnCollapse.Width) / 2, 46);
                brandBar.Height = 80;
            }
            else
            {
                icon.Location = new Point(16, 17);
                _btnCollapse.Location = new Point(brandBar.Width - _btnCollapse.Width - 14, 20);
                brandBar.Height = 68;
            }
        };
        brandBar.Controls.AddRange(new Control[] { icon, _lblBrandText, _btnCollapse });

        // Sidebar Search Input (Image 3 SEDA style)
        var searchHost = new Panel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(12, 2, 12, 8), BackColor = Color.Transparent };
        var searchBox = new RoundedPanel { Dock = DockStyle.Fill, Radius = 10 };
        _txtNavSearch.Location = new Point(12, 8); _txtNavSearch.Width = 190; _txtNavSearch.BorderStyle = BorderStyle.None;
        _txtNavSearch.PlaceholderText = "Search menu..."; _txtNavSearch.Font = Theme.UiFont(9f);
        _txtNavSearch.TextChanged += (_, _) =>
        {
            var q = _txtNavSearch.Text.Trim().ToLower();
            foreach (var b in _navButtons) b.Visible = q == "" || ((string)b.Tag!).ToLower().Contains(q);
            foreach (var s in _navSectionLabels) s.Visible = q == "";
        };
        searchBox.Controls.Add(_txtNavSearch);
        searchHost.Controls.Add(searchBox);

        var bottomBar = new Panel { Dock = DockStyle.Bottom, Height = 104, Padding = new Padding(12, 6, 12, 12), BackColor = Color.Transparent };
        var btnProfileSide = UiFactory.OutlineButton("My Profile", Theme.GetPalette(_isDark), 216, 38);
        btnProfileSide.IconKind = VectorIconKind.Users;
        btnProfileSide.Dock = DockStyle.Top;
        btnProfileSide.Click += (_, _) => ProfileModal.Show(_user, _dbFactory, Theme.GetPalette(_isDark), async () => { _isDark = _user.ThemePreference != "light"; _lblSubWelcome.Text = $"Welcome back, {_user.FullName}  •  {Theme.GetRoleDisplayName(_user.Role)}"; ApplyTheme(); await RefreshDashboardAsync(); });
        var signWrap = new Panel { Dock = DockStyle.Bottom, Height = 40, BackColor = Color.Transparent };
        _btnSignOut.Click += (_, _) => { SignedOut = true; Close(); };
        signWrap.Controls.Add(_btnSignOut);
        bottomBar.Controls.Add(signWrap);
        bottomBar.Controls.Add(btnProfileSide);

        var navPanel = _navPanel;
        BuildNavigation();

        _sidebarCard.Controls.Add(navPanel);
        _sidebarCard.Controls.Add(bottomBar);
        _sidebarCard.Controls.Add(searchHost);
        _sidebarCard.Controls.Add(brandBar);
        _sidebarHost.Controls.Add(_sidebarCard);

        // Main Host with clean outer breathing room
        _mainHost.Dock = DockStyle.Fill;
        _mainHost.Padding = new Padding(
            Spacing.PageLeftRight, Spacing.PageTopBottom,
            Spacing.PageLeftRight, Spacing.PageTopBottom);

        var headerWrap = new Panel { Dock = DockStyle.Top, Height = 76, Padding = new Padding(0, 0, 0, 8) };
        var avatar = new Panel { Size = new Size(38, 38), Location = new Point(18, 15), BackColor = Color.Transparent };
        avatar.Cursor = Cursors.Hand; avatar.Click += (_, _) => ProfileModal.Show(_user, _dbFactory, Theme.GetPalette(_isDark), async () => { _isDark = _user.ThemePreference != "light"; _lblSubWelcome.Text = $"Welcome back, {_user.FullName}  •  {Theme.GetRoleDisplayName(_user.Role)}"; ApplyTheme(); await RefreshDashboardAsync(); }); avatar.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var br = new LinearGradientBrush(new Rectangle(0, 0, 38, 38), Theme.GetRoleAccent(_user.Role), Theme.ElectricBlue, 45f);
            e.Graphics.FillEllipse(br, 0, 0, 37, 37);
            var initials = string.Concat(_user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(x => x[0])).ToUpper();
            using var f = Theme.UiFont(10f, true);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            e.Graphics.DrawString(initials, f, Brushes.White, new RectangleF(0, 0, 38, 38), sf);
        };

        _lblWorkspace.Text = Theme.GetWorkspaceName(_user.Role); _lblWorkspace.Cursor = Cursors.Hand; _lblWorkspace.Click += (_, _) => ProfileModal.Show(_user, _dbFactory, Theme.GetPalette(_isDark), async () => { _isDark = _user.ThemePreference != "light"; _lblSubWelcome.Text = $"Welcome back, {_user.FullName}  -  {Theme.GetRoleDisplayName(_user.Role)}"; ApplyTheme(); await RefreshDashboardAsync(); });
        _lblWorkspace.Font = Theme.UiFont(14f, true);
        _lblWorkspace.AutoSize = false;
        _lblWorkspace.AutoEllipsis = true;
        _lblWorkspace.TextAlign = ContentAlignment.MiddleLeft;
        _lblWorkspace.Location = new Point(68, 10);
        _lblWorkspace.Size = new Size(420, 28);
        _lblSubWelcome.Text = $"Welcome back, {_user.FullName}  -  {Theme.GetRoleDisplayName(_user.Role)}";
        _lblSubWelcome.Font = Theme.UiFont(9.5f);
        _lblSubWelcome.AutoSize = false;
        _lblSubWelcome.AutoEllipsis = true;
        _lblSubWelcome.TextAlign = ContentAlignment.MiddleLeft;
        _lblSubWelcome.Location = new Point(68, 38);
        _lblSubWelcome.Size = new Size(520, 22);

        var rightBar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 15, 0, 0),
            Margin = Padding.Empty
        };
        _lblPeriod.Text = "Active Period";
        _lblPeriod.AutoSize = true;
        _lblPeriod.Font = Theme.UiFont(9.5f, true);
        _lblPeriod.Padding = new Padding(12, 7, 12, 7);
        _lblPeriod.Margin = new Padding(0, 0, 8, 0);
        _btnCloudSync.IconKind = VectorIconKind.Refresh; _btnCloudSync.Margin = new Padding(0, 0, 8, 0);
        _btnSummary.IconKind = VectorIconKind.Chart; _btnSummary.Margin = new Padding(0, 0, 8, 0);
        _btnSummary.Text = ExportService.SummaryTitleFor(_user.Role);
        _btnSummary.Size = new Size(SummaryButtonWidth(_btnSummary.Text), 34);
        _btnTheme.IconKind = VectorIconKind.Sliders;
        _btnTheme.Text = _isDark ? "Light Mode" : "Dark Mode"; _btnTheme.Margin = new Padding(0, 0, 8, 0);
        _btnTheme.Click += async (_, _) => { _isDark = !_isDark; _btnTheme.Text = _isDark ? "Light Mode" : "Dark Mode"; await _dashSvc.SaveThemeAsync(_user.UserID, _isDark ? "dark" : "light"); ApplyTheme(); await RefreshDashboardAsync(); };
        _btnBell.IconKind = VectorIconKind.Bell;
        _btnBell.Text = "Alerts (0)"; _btnBell.Margin = new Padding(0, 0, 8, 0);
        _btnBell.Click += (_, _) => RenderScreen(_user.Role switch
        {
            UserRole.FinanceManager => "Smart Alerts",
            UserRole.OfficeClerk => "My Notifications",
            _ => "Notifications Overview"
        });
        _btnRefresh.IconKind = VectorIconKind.Refresh; _btnRefresh.Margin = Padding.Empty;
        _btnRefresh.Click += async (_, _) => await RefreshDashboardAsync();
        _btnSummary.Visible = _user.Role != UserRole.OfficeClerk;
        _btnCloudSync.Visible = _user.Role is UserRole.SuperAdmin or UserRole.Accountant or UserRole.FinanceManager;
        _btnCloudSync.Click += (_, _) => RenderScreen("Cloud Sync & Comparison");
        _btnSummary.Click += (_, _) => ExportRoleSummary();

        void PositionRightBar()
        {
            if (_headerCard.ClientSize.Width <= 0) return;

            // Keep the header uncluttered on laptop widths. Full context returns
            // on wide monitors, while the essential theme/bell/refresh controls
            // always stay visible.
            int width = _headerCard.ClientSize.Width;
            bool full = width >= 1460;
            bool medium = width >= 1180;

            bool showPeriod = medium;
            bool showSummary = full && _user.Role != UserRole.OfficeClerk;
            bool showCloud = full && _user.Role is UserRole.SuperAdmin or UserRole.Accountant or UserRole.FinanceManager;
            bool showWelcome = medium;

            if (_lblPeriod.Visible != showPeriod) _lblPeriod.Visible = showPeriod;
            if (_btnSummary.Visible != showSummary) _btnSummary.Visible = showSummary;
            if (_btnCloudSync.Visible != showCloud) _btnCloudSync.Visible = showCloud;
            if (_lblSubWelcome.Visible != showWelcome) _lblSubWelcome.Visible = showWelcome;

            rightBar.PerformLayout();
            rightBar.Location = new Point(Math.Max(0, width - rightBar.PreferredSize.Width - 6), 0);

            // Prevent the workspace title/welcome text from colliding with the action buttons.
            int leftTextX = 68;
            int available = Math.Max(180, rightBar.Left - leftTextX - 18);
            _lblWorkspace.Width = available;
            _lblSubWelcome.Width = available;
        }
        rightBar.SizeChanged += (_, _) => PositionRightBar();
        _headerCard.Resize += (_, _) => PositionRightBar();

        rightBar.Controls.AddRange(new Control[] { _lblPeriod, _btnCloudSync, _btnSummary, _btnTheme, _btnBell, _btnRefresh });
        _headerCard.Controls.AddRange(new Control[] { avatar, _lblWorkspace, _lblSubWelcome, rightBar });
        rightBar.BringToFront();
        PositionRightBar();
        headerWrap.Controls.Add(_headerCard);

        _readOnlyBanner.Dock = DockStyle.Top; _readOnlyBanner.Height = 34; _readOnlyBanner.Visible = _user.Role == UserRole.Auditor; _readOnlyBanner.BackColor = Color.FromArgb(20, 83, 45);
        _readOnlyBanner.Controls.Add(new Label { Text = "READ-ONLY COMPLIANCE MODE — All create, edit, post, and delete actions are disabled and enforced on the server.", ForeColor = Color.FromArgb(167, 243, 208), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 0, 0, 0), Font = Theme.UiFont(9f, true) });

        _content.Dock = DockStyle.Fill; _content.AutoScroll = true; _content.Padding = new Padding(0, 8, 0, 0);
        _mainHost.Controls.Add(_content); _mainHost.Controls.Add(_readOnlyBanner); _mainHost.Controls.Add(headerWrap);
        Controls.Add(_mainHost); Controls.Add(_sidebarHost);
        ApplyTheme();
    }

    private void BuildNavigation()
    {
        _navPanel.SuspendLayout();
        try
        {
            _navPanel.Controls.Clear();
            _navButtons.Clear();
            _navSectionLabels.Clear();
            var p = Theme.GetPalette(_isDark);

            List<NavigationEntry> entries;
            using (var db = _dbFactory())
                entries = ModuleCatalogService.GetNavigation(db, _user.Role);

            string? lastModule = null;
            foreach (var item in entries)
            {
                if (!string.Equals(lastModule, item.ModuleName, StringComparison.Ordinal))
                {
                    lastModule = item.ModuleName;
                    var section = new SidebarSectionLabel
                    {
                        Text = item.ModuleName.ToUpperInvariant(),
                        CaptionColor = p.TextMuted,
                        Visible = !_collapsed && _txtNavSearch.Text.Trim() == ""
                    };
                    _navSectionLabels.Add(section);
                    _navPanel.Controls.Add(section);
                }

                var btn = new SidebarNavButton
                {
                    Text = item.Title,
                    Tag = item.Route,
                    IconKind = item.Icon,
                    IsActive = string.Equals(item.Route, _activeScreen, StringComparison.OrdinalIgnoreCase),
                    AccentColor = Theme.GetRoleAccent(_user.Role),
                    IsDarkTheme = p.IsDark,
                    Collapsed = _collapsed,
                    Width = _collapsed ? 52 : 216
                };
                btn.Click += (_, _) => RenderScreen(item.Route);
                _navButtons.Add(btn);
                _navPanel.Controls.Add(btn);
            }
        }
        finally
        {
            _navPanel.ResumeLayout();
        }
    }

    private void ApplyTheme()
    {
        var p = Theme.GetPalette(_isDark);
        BackColor = p.Canvas; _sidebarHost.BackColor = p.Canvas; _mainHost.BackColor = p.Canvas; _content.BackColor = p.Canvas;
        _sidebarCard.BackColor = p.Sidebar; _sidebarCard.BorderColor = p.Border; _sidebarCard.CornerGlowColor = Theme.GetRoleAccent(_user.Role);
        _headerCard.BackColor = p.Surface; _headerCard.BorderColor = p.Border;
        _lblWorkspace.ForeColor = p.TextPrimary; _lblSubWelcome.ForeColor = p.TextSecondary; _lblBrandText.ForeColor = p.TextPrimary;
        _lblPeriod.BackColor = p.Elevated; _lblPeriod.ForeColor = p.TextSecondary;

        if (_txtNavSearch.Parent is RoundedPanel sb)
        {
            sb.BackColor = p.Input; sb.BorderColor = p.Border;
            _txtNavSearch.BackColor = p.Input; _txtNavSearch.ForeColor = p.TextPrimary;
        }

        var hoverBg = p.IsDark ? Color.FromArgb(32, 43, 68) : Color.FromArgb(226, 232, 240);
        foreach (var mb in new[] { _btnCloudSync, _btnSummary, _btnTheme, _btnBell, _btnRefresh, _btnSignOut, _btnCollapse })
        {
            mb.FillColor = p.Elevated; mb.HoverColor = hoverBg; mb.BorderColor = p.Border;
            mb.ForeColor = mb == _btnBell ? Theme.StatusWarning : p.TextPrimary;
            mb.Invalidate();
        }
        foreach (var b in _navButtons) { b.IsDarkTheme = p.IsDark; b.ActiveTextColor = p.TextPrimary; b.InactiveTextColor = p.SidebarText; b.Invalidate(); }
    }

    private async Task RefreshDashboardAsync()
    {
        _snap = await _dashSvc.LoadAsync(_user.UserID);
        _lblPeriod.Text = $"{_snap.CurrentPeriodName} • {_snap.CurrentPeriodStatus}";
        _btnBell.Text = $"Alerts ({_snap.UnreadAlertCount})";
        RenderScreen(_activeScreen);
    }

    private void OnModuleCatalogChanged()
    {
        BuildNavigation();
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.K)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            ShowCommandPalette();
            return;
        }

        if (e.KeyCode == Keys.F5)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            _ = RefreshDashboardAsync();
        }
    }

    private void ShowCommandPalette()
    {
        var p = Theme.GetPalette(_isDark);
        List<NavigationEntry> all;
        using (var db = _dbFactory())
            all = ModuleCatalogService.GetNavigation(db, _user.Role);

        var dlg = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(620, 480),
            BackColor = p.Canvas,
            ShowInTaskbar = false,
            KeyPreview = true
        };

        var card = UiFactory.Card(p);
        card.Dock = DockStyle.Fill;
        card.CornerGlowColor = Theme.ElectricBlue;
        card.Padding = new Padding(20, 16, 20, 16);

        var title = UiFactory.Label("Command Palette", p, 12f, true);
        title.Location = new Point(22, 18);
        var hint = UiFactory.Label("Type, then press Enter", p, 8.5f, false, p.TextMuted);
        hint.Location = new Point(22, 44);

        var search = UiFactory.Input(p, 520);
        search.Location = new Point(22, 70);
        search.PlaceholderText = "Jump to a screen or module…";

        var list = new ListBox
        {
            Location = new Point(22, 118),
            Size = new Size(520, 330),
            BorderStyle = BorderStyle.None,
            BackColor = p.Surface,
            ForeColor = p.TextPrimary,
            Font = Theme.UiFont(10f),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 46,
            IntegralHeight = false
        };

        void Repopulate()
        {
            var q = search.Text.Trim().ToLowerInvariant();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var entry in all.Where(x =>
                         q == "" ||
                         x.Title.ToLowerInvariant().Contains(q) ||
                         x.ModuleName.ToLowerInvariant().Contains(q)))
            {
                list.Items.Add(entry);
            }
            list.EndUpdate();
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }

        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var entry = (NavigationEntry)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using var bg = new SolidBrush(selected
                ? (p.IsDark ? Color.FromArgb(38, 59, 102) : Color.FromArgb(219, 234, 254))
                : p.Surface);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var titleFont = Theme.UiFont(10f, true);
            using var subFont = Theme.UiFont(8.3f);
            using var titleBrush = new SolidBrush(selected ? Theme.ElectricBlue : p.TextPrimary);
            using var subBrush = new SolidBrush(p.TextMuted);
            e.Graphics.DrawString(entry.Title, titleFont, titleBrush, e.Bounds.X + 14, e.Bounds.Y + 4);
            e.Graphics.DrawString(entry.ModuleName, subFont, subBrush, e.Bounds.X + 14, e.Bounds.Y + 25);
        };

        NavigationEntry? chosen = null;
        void Choose()
        {
            if (list.SelectedItem is not NavigationEntry entry) return;
            chosen = entry;
            dlg.Close();
        }

        search.TextChanged += (_, _) => Repopulate();
        list.DoubleClick += (_, _) => Choose();
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down)
            {
                if (list.Items.Count > 0)
                    list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (list.Items.Count > 0)
                    list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                Choose();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                dlg.Close();
            }
        };
        dlg.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) dlg.Close(); };

        card.Controls.AddRange(new Control[] { title, hint, search, list });
        dlg.Controls.Add(card);
        dlg.Shown += (_, _) => search.Focus();
        Repopulate();
        dlg.ShowDialog(this);
        dlg.Dispose();

        if (chosen is not null) RenderScreen(chosen.Route);
    }

    private UserControl? ResolveCustomModuleView(string screenName, Palette p)
    {
        using var db = _dbFactory();
        var lower = screenName.ToLowerInvariant();
        var module = db.SystemModules.FirstOrDefault(m =>
            !m.IsBuiltIn && m.DisplayName.ToLower() == lower);
        return module is null
            ? null
            : new CustomModuleView(_dbFactory, _user, p, module.DisplayName, RenderScreen);
    }

    private void RenderScreen(string screenName)
    {
        // Single authoritative gate: even programmatic navigation (dashboard
        // shortcut buttons, alert links) cannot open a screen the role does not own.
        bool allowed;
        using (var db = _dbFactory())
            allowed = ModuleCatalogService.CanAccess(db, _user.Role, screenName);
        if (!allowed)
        {
            screenName = "Dashboard";
        }

        _activeScreen = screenName;
        _content.Controls.Clear();
        var p = Theme.GetPalette(_isDark);
        foreach (var b in _navButtons) { b.IsActive = (string)b.Tag! == screenName; b.Invalidate(); }

        if (screenName != "Dashboard")
        {
            var headerPanel = new Panel { Dock = DockStyle.Top, Height = 42 };
            headerPanel.Controls.Add(UiFactory.Label(screenName, p, 16.5f, true));
            UserControl? moduleView = screenName switch
            {
                "Cloud Sync & Comparison" => new CloudSyncComparisonView(_dbFactory, _user, p),
                "Users & Roles" => new UsersRolesView(_dbFactory, _user, p),
                "Departments" => new DepartmentsView(_dbFactory, _user, p),
                "Fiscal Periods" => new FiscalPeriodsView(_dbFactory, _user, p),
                "Audit Trail" => new AuditTrailView(_dbFactory, _user, p),
                "Alert Rules & Thresholds" => new AlertRulesView(_dbFactory, _user, p),
                "Module Manager" => _user.Role == UserRole.SuperAdmin
                    ? new ModuleManagerView(_dbFactory, _user, p, OnModuleCatalogChanged)
                    : null,
                "Chart of Accounts" => new ChartOfAccountsView(_dbFactory, _user, p),
                "Tax Codes" => new TaxCodesView(_dbFactory, _user, p),
                "Journal Entries" => new JournalEntriesView(_dbFactory, _user, p),
                "Customers" => new CustomersView(_dbFactory, _user, p),
                "Vendors" => new VendorsView(_dbFactory, _user, p),
                "Invoices (AR)" => new InvoicesView(_dbFactory, _user, p),
                "Vendor Bills (AP)" => new BillsView(_dbFactory, _user, p),
                "Disbursements" => new DisbursementsView(_dbFactory, _user, p),
                "AR/AP Aging" => new AgingView(_dbFactory, _user, p),
                "New Expense Claim" => new NewExpenseClaimView(_dbFactory, _user, p, () => RenderScreen("My Claims")),
                "My Claims" => new MyClaimsView(_dbFactory, _user, p),
                "Vendor Directory" => new VendorDirectoryView(_dbFactory, p),
                "Approval Queue" => new ApprovalsView(_dbFactory, _user, p),
                "Budgets & Limits" => new BudgetsView(_dbFactory, _user, p),
                "Budget vs Actual" => new BudgetVsActualView(_dbFactory, p),
                "QoQ Comparison" => new QoQComparisonView(_dbFactory, p),
                "Projections" => new ProjectionsView(_dbFactory, _user, p),
                "Smart Alerts" => new SmartAlertsView(_dbFactory, _user, p, s => RenderScreen(s)),
                "My Notifications" => new ClerkNotificationsView(_dbFactory, _user, p, s => RenderScreen(s)),
                "Notifications Overview" => new NotificationsOverviewView(_dbFactory, _user, p),
                "Financial Statements" => new FinancialStatementsView(_dbFactory, _user, p),
                "Tax Summary" => new TaxSummaryView(_dbFactory, _user, p),
                "Sales & CRM" => new CrmPipelineView(_dbFactory, _user, p),
                "Database Backup & Restore" => _user.Role == UserRole.SuperAdmin
                    ? new DatabaseMaintenanceView(_dbFactory, _user, p)
                    : null,
                _ => ResolveCustomModuleView(screenName, p)
            };
            if (moduleView is not null)
            {
                moduleView.AutoScroll = true;
                moduleView.MinimumSize = Size.Empty;
                _content.Controls.Add(moduleView);
                _content.Controls.Add(headerPanel);
                return;
            }
        }

        if (_snap is null) return;
        Control dash = _user.Role switch
        {
            UserRole.SuperAdmin => BuildSuperAdminDashboard(p, _snap),
            UserRole.Accountant => BuildAccountantDashboard(p, _snap),
            UserRole.FinanceManager => BuildFinanceManagerDashboard(p, _snap),
            UserRole.OfficeClerk => BuildClerkDashboard(p, _snap),
            _ => BuildAuditorDashboard(p, _snap)
        };
        dash.Dock = DockStyle.Top;
        dash.MinimumSize = new Size(1020, 680);
        dash.Height = Math.Max(680, _content.ClientSize.Height - 20);
        _content.Resize += (_, _) => { if (dash.Parent == _content) dash.Width = Math.Max(1020, _content.ClientSize.Width - 20); };
        _content.Controls.Add(dash);
    }

    private static RoundedPanel MakeSectionCard(Palette p, string title, Color? glow = null, Control? headerRight = null)
    {
        var card = UiFactory.Card(p);
        card.Dock = DockStyle.Fill;
        card.CornerGlowColor = glow;
        card.Padding = new Padding(18, 44, 18, 14);
        card.Controls.Add(MakeStaticLabel(title, 8.5f, true, p.TextSecondary, 18, 15));
        if (headerRight is not null)
        {
            headerRight.Location = new Point(card.Width - headerRight.Width - 18, 10);
            headerRight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Controls.Add(headerRight);
        }
        return card;
    }

    private Control BuildSuperAdminDashboard(Palette p, DashboardSnapshot s)
    {
        var accent = Theme.GetRoleAccent(UserRole.SuperAdmin);
        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 126f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));

        root.Controls.Add(Build4KpiRow(p, new[]
        {
            (VectorIconKind.Users, "Active Users", s.ActiveUsers.ToString(), "Enabled ERP accounts", accent),
            (VectorIconKind.Lock, "Locked Accounts", s.LockedAccounts.ToString(), $"{s.UsersWithFailedLogins} with failed attempts", s.LockedAccounts > 0 ? Theme.StatusDanger : Theme.StatusSuccess),
            (VectorIconKind.Shield, "Audit Log Events", s.TotalAuditLogs.ToString(), $"{s.AuditEventsToday} recorded today", Theme.ElectricBlue),
            (VectorIconKind.Bell, "Active Alert Rules", s.ActiveAlertRules.ToString(), "Smart Engine thresholds", Theme.StatusWarning)
        }), 0, 0);

        var mid = SplitTwoCols(55f, 45f);
        var chartCard = MakeSectionCard(p, "SYSTEM AUDIT EVENTS BY ACTION TYPE", accent); chartCard.Margin = new Padding(0, 0, 10, 12);
        var cCanvas = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        cCanvas.Paint += (_, e) => DrawBarChart(e.Graphics, cCanvas.ClientRectangle, p, s.AuditByActionChart, accent, null, "", "Count", null);
        chartCard.Controls.Add(cCanvas);

        var btnManageFp = UiFactory.OutlineButton("Manage Periods", p, 122, 28);
        btnManageFp.Click += (_, _) => RenderScreen("Fiscal Periods");
        var fpCard = MakeSectionCard(p, "FISCAL PERIOD LOCK STATUS", Theme.ElectricBlue, btnManageFp); fpCard.Margin = new Padding(10, 0, 0, 12);
        var fpFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        foreach (var fp in s.FiscalPeriods)
            fpFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Calendar, fp.Status == FiscalPeriodStatus.Open ? Theme.StatusSuccess : Theme.StatusDanger, fp.PeriodName, $"{fp.StartDate:yyyy-MM-dd} to {fp.EndDate:yyyy-MM-dd}", fp.Status.ToString()));
        fpCard.Controls.Add(fpFlow);

        mid.Controls.Add(chartCard, 0, 0); mid.Controls.Add(fpCard, 1, 0);
        root.Controls.Add(mid, 0, 1);

        var bot = SplitTwoCols(58f, 42f);
        var audCard = MakeSectionCard(p, "RECENT SECURITY & TRANSACTION AUDIT LOGS"); audCard.Margin = new Padding(0, 0, 10, 0);
        var audGrid = UiFactory.Grid(p); audGrid.Dock = DockStyle.Fill;
        audGrid.Columns.Add("ID", "Log"); audGrid.Columns[0].Width = 48; audGrid.Columns.Add("Time", "Time"); audGrid.Columns.Add("User", "User"); audGrid.Columns.Add("Ent", "Entity"); audGrid.Columns.Add("Act", "Action");
        foreach (var a in s.RecentAudits.Take(5)) audGrid.Rows.Add(a.LogID, a.Time, a.User, a.Entity, a.Action);
        audCard.Controls.Add(audGrid);

        var ruleCard = MakeSectionCard(p, "CONFIGURED ALERT THRESHOLDS"); ruleCard.Margin = new Padding(10, 0, 0, 0);
        var rFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        foreach (var r in s.AlertRules)
            rFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Bell, Theme.StatusWarning, r.RuleCode, r.RuleName, $"{r.ThresholdValue:N0}%"));
        ruleCard.Controls.Add(rFlow);

        bot.Controls.Add(audCard, 0, 0); bot.Controls.Add(ruleCard, 1, 0);
        root.Controls.Add(bot, 0, 2);
        return root;
    }

    private Control BuildAccountantDashboard(Palette p, DashboardSnapshot s)
    {
        var accent = Theme.GetRoleAccent(UserRole.Accountant);
        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));

        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));

        var cashCard = new RoundedPanel { Dock = DockStyle.Fill, Radius = 18, GradientStart = Theme.BrandNavy, GradientEnd = Theme.BrandNavyDeep, ShowDiagonalDecor = true, BorderColor = Color.FromArgb(80, Theme.BrandLightBlue), Margin = new Padding(0, 0, 10, 0) };
        cashCard.Controls.Add(MakeStaticLabel("1110 • CASH & EQUIVALENTS", 8.5f, true, Theme.BrandLightBlue, 22, 18));
        cashCard.Controls.Add(MakeStaticLabel($"₱{s.CashBalance:N2}", 21f, true, Color.White, 22, 44));
        cashCard.Controls.Add(MakeStaticLabel($"AR: ₱{s.ReceivablesBalance:N2}   •   AP: ₱{s.PayablesBalance:N2}", 9f, false, Color.FromArgb(205, 225, 245), 22, 98));
        cashCard.Controls.Add(MakeStaticLabel($"Drafts Pending Post: {s.DraftDocs}   •   TB: {(s.TrialBalanceBalanced ? "Balanced" : "Check")}", 8.5f, true, Theme.BrandLightBlue, 22, 126));

        var vatCard = UiFactory.Card(p); vatCard.Dock = DockStyle.Fill; vatCard.CornerGlowColor = accent; vatCard.Margin = new Padding(4, 0, 10, 0);
        vatCard.Controls.Add(MakeStaticLabel($"VAT & EWT POSITION ({s.CurrentPeriodName})", 8.5f, true, p.TextSecondary, 18, 16));
        var vatLabel = s.NetVatPosition >= 0 ? $"Net VAT Payable: ₱{s.NetVatPosition:N2}" : $"Excess Input VAT: ₱{Math.Abs(s.NetVatPosition):N2}";
        vatCard.Controls.Add(MakeStaticLabel(vatLabel, 14.5f, true, p.TextPrimary, 18, 42));
        vatCard.Controls.Add(MakeStaticLabel($"Output VAT: ₱{s.OutputVat:N2}", 9f, false, Theme.StatusSuccess, 18, 82));
        vatCard.Controls.Add(MakeStaticLabel($"Input VAT: ₱{s.InputVat:N2}", 9f, false, Theme.BrandLightBlue, 18, 104));
        vatCard.Controls.Add(MakeStaticLabel($"Withholding Remittance: ₱{s.WithholdingTotal:N2}", 9f, false, Theme.StatusWarning, 18, 126));

        var qaCard = MakeSectionCard(p, "QUICK ACCOUNTING ACTIONS", accent); qaCard.Margin = new Padding(4, 0, 0, 0);
        qaCard.Padding = new Padding(14, 40, 14, 14);
        var qaGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        qaGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f)); qaGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        qaGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f)); qaGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        ModernButton QuickBtn(string t, string target)
        {
            var b = UiFactory.Button(t, Theme.ElectricBlue, Color.White, 120, 36);
            b.Dock = DockStyle.Fill; b.Margin = new Padding(4); b.Font = Theme.UiFont(8.8f, true);
            b.Click += (_, _) => RenderScreen(target);
            return b;
        }
        qaGrid.Controls.Add(QuickBtn("+ Journal Entry", "Journal Entries"), 0, 0);
        qaGrid.Controls.Add(QuickBtn("+ Invoice (AR)", "Invoices (AR)"), 1, 0);
        qaGrid.Controls.Add(QuickBtn("+ Vendor Bill", "Vendor Bills (AP)"), 0, 1);
        qaGrid.Controls.Add(QuickBtn("Collect / Pay", "Disbursements"), 1, 1);
        qaCard.Controls.Add(qaGrid);

        top.Controls.Add(cashCard, 0, 0); top.Controls.Add(vatCard, 1, 0); top.Controls.Add(qaCard, 2, 0);
        root.Controls.Add(top, 0, 0);

        var mid = SplitTwoCols(50f, 50f);
        var revCard = MakeSectionCard(p, "QUARTERLY REVENUE vs EXPENSE", accent); revCard.Margin = new Padding(0, 0, 10, 12);
        var c1 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        c1.Paint += (_, e) => DrawBarChart(e.Graphics, c1.ClientRectangle, p, s.QuarterlyRevVsExp, accent, Theme.StatusWarning, "₱", "Revenue", "Expense");
        revCard.Controls.Add(c1);

        var ageCard = MakeSectionCard(p, "AR vs AP AGING BUCKETS", Theme.StatusSuccess); ageCard.Margin = new Padding(10, 0, 0, 12);
        var c2 = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        c2.Paint += (_, e) => DrawBarChart(e.Graphics, c2.ClientRectangle, p, s.AgingExposureChart, Theme.StatusSuccess, Theme.StatusDanger, "₱", "AR", "AP");
        ageCard.Controls.Add(c2);

        mid.Controls.Add(revCard, 0, 0); mid.Controls.Add(ageCard, 1, 0);
        root.Controls.Add(mid, 0, 1);

        var jCard = MakeSectionCard(p, "RECENT GENERAL LEDGER JOURNAL ENTRIES"); jCard.Margin = new Padding(0);
        var jGrid = UiFactory.Grid(p); jGrid.Dock = DockStyle.Fill;
        jGrid.Columns.Add("No", "Entry #"); jGrid.Columns.Add("Date", "Posting Date"); jGrid.Columns.Add("Desc", "Description");
        jGrid.Columns.Add("Amt", "Amount"); jGrid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        jGrid.Columns.Add("Status", "Status");
        foreach (var j in s.RecentJournals) jGrid.Rows.Add(j.EntryNo, j.Date, j.Description, $"₱{j.Amount:N2}", j.Status);
        jCard.Controls.Add(jGrid);
        root.Controls.Add(jCard, 0, 2);
        return root;
    }

    private Control BuildFinanceManagerDashboard(Palette p, DashboardSnapshot s)
    {
        var accent = Theme.GetRoleAccent(UserRole.FinanceManager);
        var layout = new TableLayoutPanel { ColumnCount = 2, RowCount = 1 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47f));

        // LEFT COLUMN: Hero Balance + Smooth Area-Wave Statistics + 3 KPIs
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(0, 0, 12, 0) };
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 148f));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 142f));

        // Hero Glass Card (Image 2 Total Balance + View Report pill)
        var hero = new RoundedPanel { Dock = DockStyle.Fill, Radius = 18, GradientStart = Theme.BrandNavy, GradientEnd = p.Surface, ShowDiagonalDecor = true, BorderColor = Color.FromArgb(85, Theme.BrandLightBlue), Margin = new Padding(0, 0, 0, 12) };
        hero.Controls.Add(MakeStaticLabel($"{s.CurrentPeriodName} ACTUAL SPEND vs ₱{s.QuarterBudget:N0} BUDGET", 8.5f, true, Theme.BrandLightBlue, 22, 18));
        hero.Controls.Add(MakeStaticLabel($"₱{s.QuarterActualSpend:N2}", 22f, true, Color.White, 22, 44));
        hero.Controls.Add(MakeStaticLabel($"↑ {s.BudgetUtilizationPct}% Budget Used  •  Cash ₱{s.CashBalance:N2}  •  Current Ratio {s.CurrentRatio:N2}", 9f, true, Theme.StatusWarning, 22, 96));
        var btnProj = UiFactory.Button("View Projections", Theme.ElectricBlue, Color.White, 138, 34);
        btnProj.Location = new Point(hero.Width - 160, 52); btnProj.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnProj.Click += (_, _) => RenderScreen("Projections");
        hero.Controls.Add(btnProj);
        left.Controls.Add(hero, 0, 0);

        // Smooth Area Wave Chart Card (Image 2 Statistics + Image 4 Revenue Report)
        var waveCard = MakeSectionCard(p, "SPEND TRAJECTORY & NEXT-QUARTER OLS FORECAST (R² = " + (s.ProjectionRSquared?.ToString("F2") ?? "0.99") + ")", Theme.ElectricBlue);
        waveCard.Margin = new Padding(0, 0, 0, 12);
        var wave = new AreaWaveChartControl
        {
            Dock = DockStyle.Fill,
            WaveColor = Theme.ElectricViolet,
            TextColor = p.TextSecondary,
            GridColor = p.Border,
            Labels = s.QuarterlyRevVsExp.Select(x => x.Label).Concat(new[] { "Next Qtr*" }).ToArray(), Values = s.QuarterlyRevVsExp.Select(x => (float)x.Value2).Concat(new[] { (float)s.ProjectedNextQuarterSpend }).ToArray(),
            CapValue = s.NextQuarterBudgetCap > 0 ? (float)s.NextQuarterBudgetCap : null
        };
        waveCard.Controls.Add(wave);
        left.Controls.Add(waveCard, 0, 1);

        // 3 Executive KPI Tiles at Bottom-Left
        var mid3 = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        for (int i = 0; i < 3; i++) mid3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        var execTiles = new[]
        {
            (VectorIconKind.TrendUp, "Potential Saving", $"₱{s.TopSurgeSaving:N0}", "IT Surge Drivers", accent),
            (VectorIconKind.Scale, "Op. Efficiency", $"{s.OperatingEfficiencyPct}%", "Margin Ratio", Theme.StatusSuccess),
            (VectorIconKind.Check, "Pending Claims", s.PendingApprovalClaims.ToString(), "Approval Queue", Theme.ElectricBlue)
        };
        for (int i = 0; i < 3; i++)
        {
            var t = execTiles[i];
            var card = UiFactory.Card(p); card.Dock = DockStyle.Fill; card.CornerGlowColor = t.Item5; card.Margin = new Padding(i == 0 ? 0 : 6, 0, i == 2 ? 0 : 6, 0);
            card.Controls.Add(new IconBadgeControl { Location = new Point(16, 16), IconKind = t.Item1, BadgeBg = Color.FromArgb(30, t.Item5), SymbolColor = t.Item5 });
            card.Controls.Add(MakeStaticLabel(t.Item2, 8.5f, false, p.TextSecondary, 16, 62));
            card.Controls.Add(MakeStaticLabel(t.Item3, 14f, true, p.TextPrimary, 16, 82));
            card.Controls.Add(MakeStaticLabel(t.Item4, 8f, true, t.Item5, 16, 110));
            mid3.Controls.Add(card, i, 0);
        }
        left.Controls.Add(mid3, 0, 2);

        // RIGHT COLUMN: Donut Rings + Top Surge Drivers Feed + Department QoQ
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(12, 0, 0, 0) };
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 112f));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));

        var ringCard = UiFactory.Card(p); ringCard.Dock = DockStyle.Fill; ringCard.Margin = new Padding(0, 0, 0, 12);
        var rLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(8, 14, 8, 12) };
        for (int i = 0; i < 3; i++) rLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        var forecastPct = s.NextQuarterBudgetCap > 0 ? s.ProjectedNextQuarterSpend / s.NextQuarterBudgetCap * 100m : 0m;
        rLayout.Controls.Add(new DonutGaugeControl { Dock = DockStyle.Fill, Percent = (float)Math.Min(100m, s.BudgetUtilizationPct), RingColor = accent, RingEndColor = Theme.ElectricViolet, TrackColor = p.Elevated, Caption = "Budget Used", ValueLabel = $"{s.BudgetUtilizationPct:N1}%", ValueTextColor = p.TextPrimary, CaptionTextColor = p.TextSecondary }, 0, 0);
        rLayout.Controls.Add(new DonutGaugeControl { Dock = DockStyle.Fill, Percent = (float)Math.Min(100m, forecastPct), RingColor = Theme.StatusDanger, RingEndColor = accent, TrackColor = p.Elevated, Caption = "Next Qtr Cap", ValueLabel = $"{forecastPct:N1}%", ValueTextColor = p.TextPrimary, CaptionTextColor = p.TextSecondary }, 1, 0);
        rLayout.Controls.Add(new DonutGaugeControl { Dock = DockStyle.Fill, Percent = (float)Math.Min(100m, s.TopSurgeDrivers.FirstOrDefault()?.SharePct ?? 0m), RingColor = Theme.ElectricBlue, RingEndColor = Theme.ElectricViolet, TrackColor = p.Elevated, Caption = "Top Driver", ValueLabel = $"{(s.TopSurgeDrivers.FirstOrDefault()?.SharePct ?? 0m):N1}%", ValueTextColor = p.TextPrimary, CaptionTextColor = p.TextSecondary }, 2, 0);
        ringCard.Controls.Add(rLayout);
        right.Controls.Add(ringCard, 0, 0);

        var btnAlerts = UiFactory.OutlineButton("Open Smart Alerts", p, 140, 28);
        btnAlerts.Click += (_, _) => RenderScreen("Smart Alerts");
        var feedCard = MakeSectionCard(p, "TOP COST SURGE DRIVERS", accent, btnAlerts); feedCard.Margin = new Padding(0, 0, 0, 12);
        var feedList = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        foreach (var d in s.TopSurgeDrivers)
            feedList.Controls.Add(MakeFeedRow(p, d.Classification == "RecurringVendorSurge" ? VectorIconKind.TrendUp : VectorIconKind.Receipt, Theme.StatusWarning, d.Driver, $"{d.Classification} • Share {d.SharePct}%", $"+₱{d.Change:N2}"));
        feedCard.Controls.Add(feedList);
        right.Controls.Add(feedCard, 0, 1);

        var deptCard = MakeSectionCard(p, "DEPARTMENT COSTS QOQ VARIANCE", Theme.ElectricBlue);
        var dFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        foreach (var d in s.DeptVarianceRows) dFlow.Controls.Add(MakeVarianceRow(p, d));
        deptCard.Controls.Add(dFlow);
        right.Controls.Add(deptCard, 0, 2);

        layout.Controls.Add(left, 0, 0); layout.Controls.Add(right, 1, 0);
        return layout;
    }

    private Control BuildClerkDashboard(Palette p, DashboardSnapshot s)
    {
        var accent = Theme.GetRoleAccent(UserRole.OfficeClerk);
        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 168f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var banner = new RoundedPanel { Dock = DockStyle.Fill, Radius = 18, GradientStart = Theme.BrandNavy, GradientEnd = p.Surface, ShowDiagonalDecor = true, BorderColor = Color.FromArgb(70, accent), Margin = new Padding(0, 0, 0, 14) };
        banner.Controls.Add(MakeStaticLabel("OFFICE CLERK WORKSPACE", 9f, true, accent, 28, 22));
        banner.Controls.Add(MakeStaticLabel("Submit receipts for reimbursement and track manager approvals.", 13f, true, Color.White, 28, 48));
        var bigBtn = UiFactory.Button("+ Submit New Expense Claim", accent, Color.Black, 280, 44);
        bigBtn.Location = new Point(28, 94); bigBtn.Font = Theme.UiFont(10.5f, true);
        bigBtn.Click += (_, _) => RenderScreen("New Expense Claim");
        banner.Controls.Add(bigBtn);
        root.Controls.Add(banner, 0, 0);

        var kRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, 0, 0, 14) };
        for (int i = 0; i < 3; i++) kRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        var items = new[]
        {
            (VectorIconKind.Receipt, "My Open Claims", s.ClerkOpenClaims.ToString(), "Draft / Submitted", accent),
            (VectorIconKind.Coins, "Pending Amount", $"₱{s.ClerkPendingTotal:N2}", "Awaiting Finance Manager", Theme.StatusWarning),
            (VectorIconKind.Bell, "My Notifications", s.UnreadAlertCount.ToString(), "Unread messages", Theme.ElectricBlue)
        };
        for (int i = 0; i < 3; i++)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = items[i].Item5; c.Margin = new Padding(i == 0 ? 0 : 8, 0, i == 2 ? 0 : 8, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(18, 20), IconKind = items[i].Item1, BadgeBg = Color.FromArgb(28, items[i].Item5), SymbolColor = items[i].Item5 });
            c.Controls.Add(MakeStaticLabel(items[i].Item2.ToUpperInvariant(), 8.5f, true, p.TextSecondary, 70, 20));
            c.Controls.Add(MakeStaticLabel(items[i].Item3, 18f, true, p.TextPrimary, 70, 42));
            c.Controls.Add(MakeStaticLabel(items[i].Item4, 8.5f, false, p.TextMuted, 70, 82));
            kRow.Controls.Add(c, i, 0);
        }
        root.Controls.Add(kRow, 0, 1);

        var bot = SplitTwoCols(60f, 40f);
        var clmCard = MakeSectionCard(p, "MY EXPENSE CLAIMS STATUS"); clmCard.Margin = new Padding(0, 0, 10, 0);
        var grid = UiFactory.Grid(p); grid.Dock = DockStyle.Fill;
        grid.Columns.Add("No", "Claim #"); grid.Columns.Add("Date", "Date"); grid.Columns.Add("Amt", "Amount"); grid.Columns.Add("Status", "Status"); grid.Columns.Add("Notes", "Remarks");
        foreach (var c in s.ClerkClaims) grid.Rows.Add(c.ClaimNumber, c.SubmissionDate.ToString("yyyy-MM-dd"), $"₱{c.Lines.Sum(l => l.Amount):N2}", c.Status.ToString(), c.ApprovalNotes ?? "-");
        clmCard.Controls.Add(grid);

        var notifCard = MakeSectionCard(p, "MY NOTIFICATIONS"); notifCard.Margin = new Padding(10, 0, 0, 0);
        var nFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        if (s.UserAlerts.Count == 0) nFlow.Controls.Add(MakeStaticLabel("No unread notifications.", 9.5f, false, p.TextMuted, 4, 12));
        else foreach (var a in s.UserAlerts) nFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Bell, accent, a.Rule.RuleCode, a.Message, a.DateCreated.ToString("MM-dd")));
        notifCard.Controls.Add(nFlow);

        bot.Controls.Add(clmCard, 0, 0); bot.Controls.Add(notifCard, 1, 0);
        root.Controls.Add(bot, 0, 2);
        return root;
    }

    private Control BuildAuditorDashboard(Palette p, DashboardSnapshot s)
    {
        var accent = Theme.GetRoleAccent(UserRole.Auditor);
        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 126f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));

        root.Controls.Add(Build4KpiRow(p, new[]
        {
            (VectorIconKind.Shield, "Audit Events Today", s.AuditEventsToday.ToString(), $"{s.TotalAuditLogs} total logs", accent),
            (VectorIconKind.Alert, "Unusual Activity Flags", (s.ReversalCount + s.UnauthorizedWriteAttempts).ToString(), $"{s.ReversalCount} reversals • {s.UnauthorizedWriteAttempts} blocked", Theme.StatusWarning),
            (VectorIconKind.Scale, "Trial Balance Check", s.TrialBalanceBalanced ? "Balanced" : "Mismatch", "Debits = Credits verified", Theme.StatusSuccess),
            (VectorIconKind.Percent, s.NetVatPosition >= 0 ? "Net VAT Payable" : "Excess Input VAT", $"₱{Math.Abs(s.NetVatPosition):N2}", s.CurrentPeriodName, Theme.ElectricBlue)
        }), 0, 0);

        var mid = SplitTwoCols(50f, 50f);
        var ageCard = MakeSectionCard(p, "AR vs AP AGING EXPOSURE (READ-ONLY)", accent); ageCard.Margin = new Padding(0, 0, 10, 12);
        var cCanvas = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        cCanvas.Paint += (_, e) => DrawBarChart(e.Graphics, cCanvas.ClientRectangle, p, s.AgingExposureChart, Theme.StatusSuccess, Theme.StatusDanger, "₱", "AR", "AP");
        ageCard.Controls.Add(cCanvas);

        var snapCard = MakeSectionCard(p, "FINANCIAL & TAX COMPLIANCE SNAPSHOT"); snapCard.Margin = new Padding(10, 0, 0, 12);
        var sFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
        sFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Coins, accent, "Cash & Equivalents (1110)", "Balance Sheet Asset", $"₱{s.CashBalance:N2}"));
        sFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Receipt, Theme.ElectricBlue, "Accounts Receivable (1120)", "Open Customer Balances", $"₱{s.ReceivablesBalance:N2}"));
        sFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Document, Theme.StatusWarning, "Accounts Payable (2110)", "Open Vendor Payables", $"₱{s.PayablesBalance:N2}"));
        sFlow.Controls.Add(MakeFeedRow(p, VectorIconKind.Percent, Theme.StatusSuccess, "Withholding Tax Remittance", "EWT / WVAT Payable", $"₱{s.WithholdingTotal:N2}"));
        snapCard.Controls.Add(sFlow);

        mid.Controls.Add(ageCard, 0, 0); mid.Controls.Add(snapCard, 1, 0);
        root.Controls.Add(mid, 0, 1);

        var audCard = MakeSectionCard(p, "RECENT AUDIT TRAIL EVENTS");
        var audGrid = UiFactory.Grid(p); audGrid.Dock = DockStyle.Fill;
        audGrid.Columns.Add("ID", "Log"); audGrid.Columns[0].Width = 50; audGrid.Columns.Add("Time", "Time"); audGrid.Columns.Add("User", "User"); audGrid.Columns.Add("Ent", "Entity"); audGrid.Columns.Add("Act", "Action");
        foreach (var a in s.RecentAudits) audGrid.Rows.Add(a.LogID, a.Time, a.User, a.Entity, a.Action);
        audCard.Controls.Add(audGrid);
        root.Controls.Add(audCard, 0, 2);
        return root;
    }

    private static TableLayoutPanel Build4KpiRow(Palette p, (VectorIconKind Icon, string Label, string Value, string Sub, Color Tint)[] items)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            var k = items[i];
            var card = UiFactory.Card(p); card.Dock = DockStyle.Fill; card.CornerGlowColor = k.Tint; card.Margin = new Padding(i == 0 ? 0 : 8, 0, i == 3 ? 0 : 8, 0);
            card.Controls.Add(new IconBadgeControl { Location = new Point(18, 20), IconKind = k.Icon, BadgeBg = Color.FromArgb(30, k.Tint), SymbolColor = k.Tint });
            card.Controls.Add(MakeStaticLabel(k.Label.ToUpperInvariant(), 8f, true, p.TextSecondary, 68, 18));
            card.Controls.Add(MakeStaticLabel(k.Value, 16.5f, true, p.TextPrimary, 68, 40));
            card.Controls.Add(MakeStaticLabel(k.Sub, 8.5f, false, p.TextMuted, 68, 76));
            row.Controls.Add(card, i, 0);
        }
        return row;
    }

    private static TableLayoutPanel SplitTwoCols(float leftPct, float rightPct)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, leftPct));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, rightPct));
        return t;
    }

    private static Panel MakeVarianceRow(Palette p, DeptCostRow d)
    {
        var row = new Panel { Size = new Size(490, 40), Margin = new Padding(0, 0, 0, 4), BackColor = Color.Transparent };
        var name = new Label
        {
            Text = d.DeptName,
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(4, 10),
            Size = new Size(186, 20),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f, true),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var amt = new Label
        {
            Text = $"?{d.Current:N0}",
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(194, 10),
            Size = new Size(96, 20),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var barWrap = new Panel { Location = new Point(298, 15), Size = new Size(92, 8), BackColor = p.Elevated };
        barWrap.Paint += (_, e) =>
        {
            var pct = Math.Clamp((float)Math.Abs(d.VariancePct) / 50f, 0.04f, 1f);
            using var br = new LinearGradientBrush(barWrap.ClientRectangle, Theme.ElectricBlue, d.VariancePct > 15 ? Theme.StatusWarning : Theme.BrandLightBlue, 0f);
            e.Graphics.FillRectangle(br, 0, 0, barWrap.Width * pct, barWrap.Height);
        };
        var delta = new Label
        {
            Text = $"{(d.VariancePct > 0 ? "?" : "?")} {d.VariancePct}%",
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(396, 10),
            Size = new Size(90, 20),
            ForeColor = d.VariancePct > 15 ? Theme.StatusWarning : p.TextSecondary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f, true),
            TextAlign = ContentAlignment.MiddleLeft
        };
        row.Controls.AddRange(new Control[] { name, amt, barWrap, delta });
        return row;
    }

    private static Panel MakeFeedRow(Palette p, VectorIconKind icon, Color tint, string title, string sub, string rightVal)
    {
        var row = new Panel { Size = new Size(455, 52), Margin = new Padding(0, 0, 0, 4), BackColor = Color.Transparent };
        row.Paint += (_, e) => { using var pen = new Pen(p.Border); e.Graphics.DrawLine(pen, 0, row.Height - 1, row.Width, row.Height - 1); };
        var badge = new IconBadgeControl { Location = new Point(2, 8), Size = new Size(34, 34), IconKind = icon, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint };
        var l1 = new Label
        {
            Text = title,
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(46, 6),
            Size = new Size(280, 20),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9.5f, true),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var l2 = new Label
        {
            Text = sub,
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(46, 26),
            Size = new Size(280, 18),
            ForeColor = p.TextSecondary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(8f),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var l3 = new Label
        {
            Text = rightVal,
            UseMnemonic = false,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(330, 14),
            Size = new Size(118, 22),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(9f, true),
            TextAlign = ContentAlignment.MiddleRight
        };
        row.Controls.AddRange(new Control[] { badge, l1, l2, l3 });
        return row;
    }

    private static void DrawBarChart(Graphics g, Rectangle rect, Palette p, List<ChartPoint> pts, Color c1, Color? c2, string unit, string legend1, string? legend2)
    {
        if (pts.Count == 0 || rect.Width < 120 || rect.Height < 90) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        decimal max = Math.Max(1m, pts.Max(x => Math.Max(x.Value1, x.Value2)) * 1.15m);
        int padL = 62, padR = 14, padT = 22, padB = 28, w = rect.Width - padL - padR, h = rect.Height - padT - padB;
        using var gridPen = new Pen(p.Border) { DashStyle = DashStyle.Dot }; using var txtBrush = new SolidBrush(p.TextSecondary); using var font = Theme.UiFont(8f);

        using var legB1 = new SolidBrush(c1); using var legB2 = new SolidBrush(c2 ?? c1);
        g.FillRectangle(legB1, rect.Width - 155, 2, 9, 9);
        g.DrawString(legend1, font, txtBrush, rect.Width - 142, 0);
        if (legend2 is not null && c2.HasValue)
        {
            g.FillRectangle(legB2, rect.Width - 78, 2, 9, 9);
            g.DrawString(legend2, font, txtBrush, rect.Width - 65, 0);
        }

        for (int i = 0; i <= 4; i++)
        {
            int y = padT + h - (h * i / 4);
            g.DrawLine(gridPen, padL, y, padL + w, y);
            var val = max * i / 4m;
            var lbl = unit == "₱" && val >= 1000m ? $"₱{val / 1000m:N0}k" : $"{val:N0}";
            g.DrawString(lbl, font, txtBrush, 2, y - 7);
        }

        float slot = w / (float)pts.Count; bool dual = c2.HasValue;
        for (int i = 0; i < pts.Count; i++)
        {
            float cx = padL + slot * i + slot * 0.2f, bw = dual ? slot * 0.24f : slot * 0.42f;
            float h1 = (float)(pts[i].Value1 / max) * h;
            if (h1 > 2)
            {
                var r1 = new Rectangle((int)cx, (int)(padT + h - h1), (int)Math.Max(6, bw), (int)Math.Max(6, h1));
                using var p1 = RoundedPanel.CreateRoundedRect(r1, 5);
                using var b1 = new LinearGradientBrush(r1, c1, Color.FromArgb(60, c1), 90f);
                g.FillPath(b1, p1);
            }
            if (dual)
            {
                float h2 = (float)(pts[i].Value2 / max) * h;
                if (h2 > 2)
                {
                    var r2 = new Rectangle((int)(cx + bw + 5), (int)(padT + h - h2), (int)Math.Max(6, bw), (int)Math.Max(6, h2));
                    using var p2 = RoundedPanel.CreateRoundedRect(r2, 5);
                    using var b2 = new LinearGradientBrush(r2, c2!.Value, Color.FromArgb(60, c2.Value), 90f);
                    g.FillPath(b2, p2);
                }
            }
            g.DrawString(pts[i].Label, font, txtBrush, cx - 2, padT + h + 6);
        }
    }

    private static Label MakeStaticLabel(string text, float size, bool bold, Color color, int x, int y) => new()
    {
        Text = text, UseMnemonic = false, ForeColor = color, BackColor = Color.Transparent,
        Font = Theme.UiFont(size, bold), AutoSize = true, Location = new Point(x, y)
    };

    /// <summary>
    /// Width needed for the role summary button so the longest label
    /// ("Accountant Summary") still renders at full size without ellipsis.
    /// </summary>
    private static int SummaryButtonWidth(string text)
    {
        using var font = Theme.UiFont(10f, true);
        int textWidth = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, 200),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        // 14px icon + 8px gap + 20px side padding + a little breathing room.
        return textWidth + 48;
    }

    private void ExportRoleSummary()
    {
        if (_snap is null) return;
        var title = ExportService.SummaryTitleFor(_user.Role);
        var stem = ExportService.SummaryFileStemFor(_user.Role);
        var p = Theme.GetPalette(_isDark);
        var (dlg, body) = UiFactory.CreateModal($"Export {title}", 460, 230, p, VectorIconKind.Chart);
        var lbl = UiFactory.Label($"Generate a plain-English {title.ToLowerInvariant()} covering cash, receivables, payables, tax, cost surges, and the next-quarter outlook.", p, 9f, false, p.TextSecondary);
        lbl.MaximumSize = new Size(410, 0); lbl.Location = new Point(2, 10);
        var btnPdf = UiFactory.Button("Export PDF", Theme.ElectricBlue, Color.White, 130, 38); btnPdf.Location = new Point(120, 106);
        var btnXls = UiFactory.OutlineButton("Export Excel", p, 130, 38); btnXls.Location = new Point(270, 106);
        btnPdf.Click += (_, _) =>
        {
            using var sfd = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = $"FinLedger_{stem}.pdf" };
            if (sfd.ShowDialog() == DialogResult.OK) { ExportService.ExportOwnerSummaryPdf(sfd.FileName, _user, _snap); UiFactory.Info($"{title} PDF saved."); dlg.Close(); }
        };
        btnXls.Click += (_, _) =>
        {
            using var sfd = new SaveFileDialog { Filter = "Excel|*.xlsx", FileName = $"FinLedger_{stem}.xlsx" };
            if (sfd.ShowDialog() == DialogResult.OK) { ExportService.ExportOwnerSummaryExcel(sfd.FileName, _user, _snap); UiFactory.Info($"{title} Excel saved."); dlg.Close(); }
        };
        body.Controls.AddRange(new Control[] { lbl, btnPdf, btnXls });
        dlg.ShowDialog();
    }
}








