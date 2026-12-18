using System.Drawing;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using FinLedger.Desktop.Services;
using FinLedger.Desktop.UI;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;

namespace FinLedger.Desktop.Screens;

public class CloudSyncComparisonView : UserControl
{
    private readonly Func<FinLedgerDbContext> _dbFactory;
    private readonly User _actor;
    private readonly Palette _p;
    private readonly FlowLayoutPanel _cardFlow = new();
    private readonly Panel _scroll = new();
    private TableLayoutPanel? _root;
    private readonly Label _lblStatus;
    private readonly Label _kLocal, _kCloud, _kPending, _kLast;

    public CloudSyncComparisonView(Func<FinLedgerDbContext> dbFactory, User actor, Palette p)
    {
        _dbFactory = dbFactory; _actor = actor; _p = p;
        Dock = DockStyle.Fill;
        BackColor = p.Canvas;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 1,
            RowCount = 3,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        _root = root;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 102f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1. Top 4 KPIs
        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        (RoundedPanel Card, Label Val) MakeKpi(string t, VectorIconKind ic, Color tint)
        {
            var c = UiFactory.Card(p); c.Dock = DockStyle.Fill; c.CornerGlowColor = tint; c.Margin = new Padding(0, 0, 10, 0);
            c.Controls.Add(new IconBadgeControl { Location = new Point(14, 22), IconKind = ic, BadgeBg = Color.FromArgb(28, tint), SymbolColor = tint });
            var l1 = UiFactory.Label(t, p, 8f, true, p.TextSecondary); l1.Location = new Point(62, 20);
            var l2 = UiFactory.Label("0", p, 14f, true); l2.Location = new Point(62, 40);
            c.Controls.AddRange(new Control[] { l1, l2 }); return (c, l2);
        }
        var c1 = MakeKpi("LOCAL DB RECORDS", VectorIconKind.Book, Theme.ElectricBlue); _kLocal = c1.Val;
        var c2 = MakeKpi("CLOUD DB RECORDS", VectorIconKind.Refresh, Theme.StatusSuccess); _kCloud = c2.Val;
        var c3 = MakeKpi("PENDING TO SYNC", VectorIconKind.Alert, Theme.StatusWarning); _kPending = c3.Val;
        var c4 = MakeKpi("LAST CLOUD SYNC", VectorIconKind.Calendar, Theme.ElectricViolet); _kLast = c4.Val; c4.Card.Margin = new Padding(0);
        kpiRow.Controls.Add(c1.Card, 0, 0); kpiRow.Controls.Add(c2.Card, 1, 0); kpiRow.Controls.Add(c3.Card, 2, 0); kpiRow.Controls.Add(c4.Card, 3, 0);

        // 2. Clean Automatic Action Bar (No manual string pasting needed!)
        var toolsCard = UiFactory.Card(p); toolsCard.Dock = DockStyle.Fill; toolsCard.AutoSize = true; toolsCard.Margin = new Padding(0, 0, 0, 14); toolsCard.Padding = new Padding(16, 14, 16, 14);
        var toolFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Color.Transparent };

        _lblStatus = UiFactory.Label("Checking MonsterASP Cloud connection...", p, 9.2f, true, Theme.BrandLightBlue);
        _lblStatus.Margin = new Padding(0, 8, 18, 8);

        var btnSync = UiFactory.Button("Sync Local → Cloud Now", Theme.ElectricBlue, Color.White, 200, 36);
        btnSync.IconKind = VectorIconKind.Refresh;
        btnSync.Margin = new Padding(0, 0, 10, 4);

        var btnAutoSync = UiFactory.OutlineButton("Auto-Sync: ON", p, 150, 36);
        btnAutoSync.Margin = new Padding(0, 0, 10, 4);

        var btnCompare = UiFactory.OutlineButton("Refresh Compare", p, 140, 36);
        btnCompare.IconKind = VectorIconKind.Refresh;
        btnCompare.Margin = new Padding(0, 0, 10, 4);
        var btnSettings = UiFactory.OutlineButton("Cloud Settings", p, 130, 36);
        btnSettings.IconKind = VectorIconKind.Sliders;
        btnSettings.Margin = new Padding(0, 0, 0, 4);

        void ApplyAutoSyncVisual()
        {
            bool on = CloudSyncBackgroundRunner.IsAutoSyncEnabled;
            btnAutoSync.Text = on ? "Auto-Sync: ON" : "Auto-Sync: OFF";
            btnAutoSync.IconKind = on ? VectorIconKind.Check : VectorIconKind.Lock;
            btnAutoSync.FillColor = on ? Theme.StatusSuccess : p.Elevated;
            btnAutoSync.GradientEndColor = on ? ControlPaint.Dark(Theme.StatusSuccess, 0.15f) : null;
            btnAutoSync.HoverColor = on
                ? ControlPaint.Light(Theme.StatusSuccess, 0.14f)
                : (p.IsDark ? Color.FromArgb(36, 48, 74) : Color.FromArgb(226, 232, 240));
            btnAutoSync.BorderColor = on ? Theme.StatusSuccess : p.Border;
            btnAutoSync.ForeColor = on ? Color.White : p.TextMuted;
            btnAutoSync.Invalidate();
        }
        ApplyAutoSyncVisual();
        btnAutoSync.Click += (_, _) =>
        {
            CloudSyncBackgroundRunner.IsAutoSyncEnabled = !CloudSyncBackgroundRunner.IsAutoSyncEnabled;
            ApplyAutoSyncVisual();
            _lblStatus.Text = CloudSyncBackgroundRunner.IsAutoSyncEnabled
                ? "Automatic 2-minute cloud sync is enabled."
                : "Automatic cloud sync paused. Manual sync still works.";
            _lblStatus.ForeColor = CloudSyncBackgroundRunner.IsAutoSyncEnabled ? Theme.StatusSuccess : p.TextMuted;
        };

        toolFlow.Controls.AddRange(new Control[] { btnSync, btnAutoSync, btnCompare, btnSettings, _lblStatus });
        toolsCard.Controls.Add(toolFlow);

        // 3. Stylized Box-by-Box Flow Panel (Expands cleanly downward!)
        _cardFlow.AutoSize = true;
        _cardFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _cardFlow.FlowDirection = FlowDirection.LeftToRight;
        _cardFlow.WrapContents = true;
        _cardFlow.BackColor = Color.Transparent;
        _cardFlow.Margin = new Padding(0);

        void UpdateWidths()
        {
            int targetW = Math.Max(640, _scroll.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 18);
            root.Width = targetW;
            _cardFlow.MaximumSize = new Size(targetW, 0);
            root.PerformLayout();
            RefreshScrollExtent();
        }
        Resize += (_, _) => UpdateWidths();
        Load += async (_, _) => { UpdateWidths(); await LoadComparisonAsync(); UpdateWidths(); };

        btnCompare.Click += async (_, _) => await LoadComparisonAsync();
        btnSync.Click += async (_, _) => await RunSyncAsync(btnSync);
        btnSettings.Click += async (_, _) => { await OpenSettingsModalAsync(); };

        root.Controls.Add(kpiRow, 0, 0);
        root.Controls.Add(toolsCard, 0, 1);
        root.Controls.Add(_cardFlow, 0, 2);

        _scroll.Dock = DockStyle.Fill;
        _scroll.AutoScroll = true;
        _scroll.BackColor = Color.Transparent;
        _scroll.Padding = new Padding(0, 0, 14, 24);
        _scroll.AutoScrollMinSize = new Size(0, 400);
        _scroll.Controls.Add(root);
        Controls.Add(_scroll);
    }

    private async Task OpenSettingsModalAsync()
    {
        var (dlg, body) = UiFactory.CreateModal("Cloud Connection Settings (DPAPI Encrypted)", 560, 250, _p, VectorIconKind.Sliders);
        var lbl = UiFactory.Label("MonsterASP Remote Access Connection String (stored encrypted per Windows user):", _p, 9f, false, _p.TextSecondary);
        lbl.Location = new Point(2, 10);
        var txt = UiFactory.Input(_p, 510); txt.Location = new Point(2, 36); txt.Text = CloudSecretStore.Read();
        var btnCancel = UiFactory.OutlineButton("Cancel", _p, 100, 36); btnCancel.Location = new Point(282, 102); btnCancel.Click += (_, _) => dlg.Close();
        var btnSave = UiFactory.Button("Save Encrypted", Theme.ElectricBlue, Color.White, 130, 36); btnSave.Location = new Point(390, 102);
        btnSave.Click += (_, _) =>
        {
            CloudSecretStore.Save(txt.Text.Trim());
            dlg.DialogResult = DialogResult.OK; dlg.Close();
        };
        body.Controls.AddRange(new Control[] { lbl, txt, btnCancel, btnSave });
        if (dlg.ShowDialog() == DialogResult.OK) await LoadComparisonAsync();
    }

    private static string ReadLocalConn()
    {
        var cfgPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var rootCfg = JsonNode.Parse(File.ReadAllText(cfgPath))!.AsObject();
        var cs = rootCfg["ConnectionStrings"]!.AsObject();
        return cs["Local"]?.GetValue<string>() ?? cs["DefaultConnection"]!.GetValue<string>()!;
    }

    private async Task LoadComparisonAsync()
    {
        var localConn = ReadLocalConn();
        var cloudConn = CloudSecretStore.Read();
        _lblStatus.Text = "Comparing Local SQL Server and MonsterASP Cloud...";
        _lblStatus.ForeColor = Theme.BrandLightBlue;

        await using var db = _dbFactory();
        var res = await CloudSyncService.CompareLocalAndCloudAsync(db, localConn, cloudConn);

        _kLocal.Text = res.TotalLocalRows.ToString("N0");
        _kCloud.Text = res.CloudReachable ? res.TotalCloudRows.ToString("N0") : "Offline";
        _kPending.Text = res.TotalPendingNew.ToString("N0");
        _kLast.Text = res.LastSyncedUtc.HasValue ? res.LastSyncedUtc.Value.ToLocalTime().ToString("MMM dd HH:mm") : "Never";

        _lblStatus.Text = res.CloudReachable
            ? $"● MonsterASP Online  |  {res.TotalPendingNew} pending record(s)"
            : $"● Cloud Offline: {res.CloudMessage}";
        _lblStatus.ForeColor = res.CloudReachable ? Theme.StatusSuccess : Theme.StatusWarning;

        _cardFlow.Controls.Clear();
        foreach (var t in res.Tables)
        {
            var cardBox = new RoundedPanel { Size = new Size(288, 150), BackColor = _p.Surface, BorderColor = _p.Border, Radius = 15, Margin = new Padding(0, 0, 12, 12) };

            var iconKind = t.TableName switch
            {
                "USERS" or "CUSTOMERS" or "VENDORS" => VectorIconKind.Users,
                "DEPARTMENTS" => VectorIconKind.Building,
                "FISCAL_PERIODS" => VectorIconKind.Calendar,
                "AUDIT_LOGS" => VectorIconKind.Shield,
                "ALERT_RULES" or "SYSTEM_ALERTS" => VectorIconKind.Bell,
                "CHART_OF_ACCOUNTS" or "JOURNAL_ENTRIES" => VectorIconKind.Book,
                "TAX_CODES" => VectorIconKind.Percent,
                "INVOICES" or "BILLS" or "EXPENSE_CLAIMS" => VectorIconKind.Receipt,
                "PAYMENTS" => VectorIconKind.Coins,
                _ => VectorIconKind.Document
            };

            var badge = new IconBadgeControl { Location = new Point(14, 14), Size = new Size(34, 34), IconKind = iconKind, BadgeBg = Color.FromArgb(30, Theme.ElectricBlue), SymbolColor = Theme.ElectricBlue };
            var lblName = new Label
            {
                Text = t.TableName,
                UseMnemonic = false,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(58, 14),
                Size = new Size(210, 22),
                Font = Theme.UiFont(9.6f, true),
                ForeColor = _p.TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var statColor = t.Status == "Synced" ? Color.FromArgb(52, 211, 153) : (t.Status.Contains("Ahead") || t.Status.Contains("Modified")) ? Color.FromArgb(251, 191, 36) : Color.FromArgb(248, 113, 113);
            var statLbl = new Label
            {
                Text = $"? {t.Status}",
                UseMnemonic = false,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(58, 38),
                Size = new Size(210, 18),
                Font = Theme.UiFont(8.2f, true),
                ForeColor = statColor,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var lblRows = new Label
            {
                Text = $"Local: {t.LocalCount}  |  Cloud: {t.CloudCount}  |  Pending: {t.PendingNewCount + t.ModifiedCount}",
                UseMnemonic = false,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(14, 70),
                Size = new Size(252, 22),
                Font = Theme.UiFont(8.5f),
                ForeColor = _p.TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var barPanel = new Panel { Location = new Point(14, 102), Size = new Size(258, 16), BackColor = _p.Input };
            barPanel.Paint += (_, e) =>
            {
                int max = Math.Max(1, Math.Max(t.LocalCount, t.CloudCount));
                float localW = (t.LocalCount / (float)max) * barPanel.Width;
                float cloudW = (t.CloudCount / (float)max) * barPanel.Width;
                using var brBlue = new SolidBrush(Theme.ElectricBlue);
                using var brGreen = new SolidBrush(Theme.StatusSuccess);
                e.Graphics.FillRectangle(brBlue, 0, 0, localW, 7);
                e.Graphics.FillRectangle(brGreen, 0, 9, cloudW, 7);
            };

            var lblLeg = UiFactory.Label("Blue: Local   ?   Green: Cloud", _p, 7.5f, false, _p.TextMuted);
            lblLeg.Location = new Point(14, 124);

            cardBox.Controls.AddRange(new Control[] { badge, lblName, statLbl, lblRows, barPanel, lblLeg });
            _cardFlow.Controls.Add(cardBox);
        }

        // The card flow grows as records are compared, so the scrollable canvas
        // must follow the real content height; otherwise the final rows are
        // unreachable on short screens.
        RefreshScrollExtent();
    }

    private void RefreshScrollExtent()
    {
        if (_root is null) return;
        _root.PerformLayout();
        int contentHeight = _root.PreferredSize.Height + 28;
        _scroll.AutoScrollMinSize = new Size(0, Math.Max(400, contentHeight));
    }

    private async Task RunSyncAsync(ModernButton btn)
    {
        var cloudConn = CloudSecretStore.Read();
        if (string.IsNullOrWhiteSpace(cloudConn))
        {
            UiFactory.Error("No cloud connection configured yet. Click 'Cloud Settings' to save your MonsterASP connection string.");
            return;
        }

        btn.Enabled = false; btn.Text = "Syncing...";
        try
        {
            var localConn = ReadLocalConn();
            await using var db = _dbFactory();
            var summary = await CloudSyncService.SyncLocalToCloudAsync(db, localConn, cloudConn, _actor.UserID);
            UiFactory.Info($"Cloud Sync Complete!\n\nInserted: {summary.TotalInserted} new rows\nUpdated: {summary.TotalUpdated} rows");
            await LoadComparisonAsync();
        }
        catch (Exception ex)
        {
            UiFactory.Error("Cloud sync failed: " + ex.Message);
        }
        finally
        {
            btn.Enabled = true; btn.Text = "Sync Local → Cloud Now";
        }
    }


}

