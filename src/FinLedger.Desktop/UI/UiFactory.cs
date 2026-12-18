using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace FinLedger.Desktop.UI;

public static class UiFactory
{
    public static Label Label(string text, Palette p, float size = 10f, bool bold = false, Color? color = null) => new()
    {
        Text = text, UseMnemonic = false, ForeColor = color ?? p.TextPrimary, BackColor = Color.Transparent,
        Font = Theme.UiFont(size, bold), AutoSize = true
    };

    /// <summary>
    /// Grows a requested button width when its caption would otherwise be
    /// clipped. This keeps every call site's explicit width as a minimum while
    /// guaranteeing that no label ends in an ellipsis after a font increase.
    /// </summary>
    private static int FitButtonWidth(string text, int requested)
    {
        var icon = IconForText(text);
        using var font = Theme.UiFont(10f, true);
        int textWidth = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, 200),
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
        int needed = textWidth + (icon.HasValue ? 14 + 8 : 0) + 30;
        return Math.Max(requested, Math.Min(520, needed));
    }

    public static ModernButton Button(string text, Color bg, Color fg, int width = 135, int height = 38) => new()
    {
        Text = text, Size = new Size(FitButtonWidth(text, width), height), FillColor = bg,
        GradientEndColor = ControlPaint.Dark(bg, 0.15f),
        HoverColor = ControlPaint.Light(bg, 0.14f), ForeColor = fg, Radius = 10,
        IconKind = IconForText(text)
    };

    public static ModernButton OutlineButton(string text, Palette p, int width = 125, int height = 38) => new()
    {
        Text = text, Size = new Size(FitButtonWidth(text, width), height), FillColor = p.Elevated,
        HoverColor = p.IsDark ? Color.FromArgb(36, 48, 74) : Color.FromArgb(226, 232, 240),
        BorderColor = p.Border, ForeColor = p.TextPrimary, Radius = 10,
        IconKind = IconForText(text)
    };

    /// <summary>
    /// Conservative affordance mapping so common toolbar actions get a crisp
    /// icon without changing individual call sites or the control architecture.
    /// </summary>
    public static VectorIconKind? IconForText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();

        if (t.StartsWith("✕", StringComparison.Ordinal)) return null;
        if (t.Contains("Approve", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Check;
        if (t.Contains("Reject", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Void", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Alert;
        if (t.Contains("Export", StringComparison.OrdinalIgnoreCase) &&
            t.Contains("Excel", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Chart;
        if (t.Contains("Export", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Document;
        if (t.Contains("Refresh", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Sync", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Restore", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Refresh;
        if (t.Contains("Backup", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Shield;
        if (t.Contains("Settings", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Threshold", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Theme", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Mode", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Filter", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Sliders;
        if (t.Contains("Profile", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("User", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Users;
        if (t.Contains("Sign Out", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Unlock", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Lock;
        if (t.Contains("Alert", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Notification", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Dismiss", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Bell;
        if (t.Contains("Summary", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Report", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Chart;
        if (t.Contains("Log", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Book;
        if (t.StartsWith("+", StringComparison.Ordinal) ||
            t.Contains("New", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Edit", StringComparison.OrdinalIgnoreCase)) return VectorIconKind.Document;
        return null;
    }

    public static ModernTextBox Input(Palette p, int width = 220) => new(p, width);
    public static ModernTextBox TextArea(Palette p, int width = 220, int height = 78) => new(p, width, height, true);
    public static ModernSelect Combo(Palette p, int width = 220) => new(p, width);
    public static ModernNumberBox NumberInput(Palette p, int width = 180) => new(p, width);
    public static ModernDateBox DateInput(Palette p, int width = 170) => new(p, width);

    public static string? PromptInput(string title, string label, string defaultVal, Palette p)
    {
        var (dlg, body) = CreateModal(title, 440, 230, p, VectorIconKind.Alert);
        var lbl = Label(label, p, 9f, false, p.TextSecondary); lbl.Location = new Point(2, 8);
        var txt = Input(p, 390); txt.Location = new Point(2, 34); txt.Text = defaultVal;
        var btnCancel = OutlineButton("Cancel", p, 96, 36); btnCancel.Location = new Point(180, 96); btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
        var btnOk = Button("Confirm", Theme.StatusDanger, Color.White, 108, 36); btnOk.Location = new Point(284, 96);
        btnOk.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
        body.Controls.AddRange(new Control[] { lbl, txt, btnCancel, btnOk });
        return dlg.ShowDialog() == DialogResult.OK ? txt.Text : null;
    }

    public static DataGridView Grid(Palette p)
    {
        var g = new DataGridView
        {
            BackgroundColor = p.Surface, BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            GridColor = p.Border, RowHeadersVisible = false, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EnableHeadersVisualStyles = false,
            RowTemplate = { Height = 44 }
        };
        g.ColumnHeadersHeight = 44;
        g.ColumnHeadersDefaultCellStyle.BackColor = p.Elevated;
        g.ColumnHeadersDefaultCellStyle.ForeColor = p.TextSecondary;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = p.Elevated;
        g.ColumnHeadersDefaultCellStyle.SelectionForeColor = p.TextSecondary;
        g.ColumnHeadersDefaultCellStyle.Font = Theme.UiFont(9f, true);
        g.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 12, 0);
        g.DefaultCellStyle.BackColor = p.Surface;
        g.DefaultCellStyle.ForeColor = p.TextPrimary;
        g.DefaultCellStyle.Padding = new Padding(12, 0, 12, 0);
        g.DefaultCellStyle.Font = Theme.UiFont(9.8f); g.DefaultCellStyle.SelectionBackColor = p.IsDark ? Color.FromArgb(26, 42, 74) : Color.FromArgb(219, 234, 254);
        g.DefaultCellStyle.SelectionForeColor = p.IsDark ? Color.White : Theme.BrandNavy;
        EnableDoubleBuffer(g);
        return g;
    }

    /// <summary>
    /// DataGridView exposes DoubleBuffered as a protected property. Turning it on
    /// removes the white flash/flicker while rows stream in and makes scrolling
    /// feel immediate on large registries.
    /// </summary>
    private static void EnableDoubleBuffer(DataGridView g)
    {
        try
        {
            typeof(DataGridView)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(g, true);
        }
        catch
        {
            // Reflection is a best-effort perf tweak; keep the grid usable if blocked.
        }
    }

    /// <summary>
    /// Applies the themed palette to editable modal line-item grids (journals,
    /// invoices and bills) and makes combo-box editing controls inherit it so
    /// dropdowns never flash a bright white surface.
    /// </summary>
    public static void StyleModalGrid(Palette p, DataGridView g)
    {
        g.EnableHeadersVisualStyles = false;
        g.BorderStyle = BorderStyle.None;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.RowHeadersVisible = false;
        g.BackgroundColor = p.Surface;
        g.GridColor = p.Border;
        g.ColumnHeadersHeight = 40;
        g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = p.Elevated,
            ForeColor = p.TextSecondary,
            SelectionBackColor = p.Elevated,
            SelectionForeColor = p.TextSecondary,
            Font = Theme.UiFont(9f, true),
            Padding = new Padding(10, 0, 10, 0)
        };
        g.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = p.Input,
            ForeColor = p.TextPrimary,
            SelectionBackColor = Color.FromArgb(40, Theme.ElectricBlue),
            SelectionForeColor = p.TextPrimary,
            Font = Theme.UiFont(9.8f),
            Padding = new Padding(8, 0, 8, 0)
        };
        g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle(g.DefaultCellStyle)
        {
            BackColor = p.IsDark ? Color.FromArgb(12, 17, 28) : Color.FromArgb(244, 247, 252)
        };

        // Combo-box columns default to FlatStyle.Standard, whose closed surface
        // ignores the palette and flashes bright white in both themes. Style
        // each combo column and paint its resting state so the arrow, text and
        // background always follow the active theme.
        foreach (DataGridViewColumn column in g.Columns)
        {
            if (column is not DataGridViewComboBoxColumn combo) continue;
            combo.FlatStyle = FlatStyle.Flat;
            combo.DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton;
            combo.DisplayStyleForCurrentCellOnly = false;
            combo.DefaultCellStyle.BackColor = p.Input;
            combo.DefaultCellStyle.ForeColor = p.TextPrimary;
            combo.DefaultCellStyle.SelectionBackColor = Color.FromArgb(40, Theme.ElectricBlue);
            combo.DefaultCellStyle.SelectionForeColor = p.TextPrimary;
        }

        g.RowTemplate.Height = 40;
        g.CellPainting += (_, e) => PaintComboCell(p, g, e);
        g.EditingControlShowing += (_, e) => ApplyModalEditingControlTheme(p, e.Control);
        EnableDoubleBuffer(g);
    }

    /// <summary>
    /// Paints the non-editing surface of a combo-box cell with the palette so it
    /// never falls back to the white system control. The live editing combo is
    /// themed separately in <see cref="ApplyModalEditingControlTheme"/>.
    /// </summary>
    private static void PaintComboCell(Palette p, DataGridView grid, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (grid.Columns[e.ColumnIndex] is not DataGridViewComboBoxColumn) return;
        if (e.Graphics is null) return;

        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        var back = selected
            ? Color.FromArgb(40, Theme.ElectricBlue)
            : e.RowIndex % 2 == 1
                ? grid.AlternatingRowsDefaultCellStyle.BackColor
                : p.Input;
        using (var brush = new SolidBrush(back))
            e.Graphics.FillRectangle(brush, e.CellBounds);

        var font = e.CellStyle?.Font ?? grid.Font;
        var text = e.FormattedValue?.ToString() ?? string.Empty;
        if (!string.IsNullOrEmpty(text))
        {
            var textRect = new Rectangle(e.CellBounds.X + 8, e.CellBounds.Y,
                Math.Max(8, e.CellBounds.Width - 34), e.CellBounds.Height);
            TextRenderer.DrawText(e.Graphics, text, font, textRect, p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        }

        // Chevron matching the shell's modern select controls.
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(p.TextSecondary, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int cx = e.CellBounds.Right - 16, cy = e.CellBounds.Top + e.CellBounds.Height / 2 - 2;
        e.Graphics.DrawLines(pen, new[]
        {
            new Point(cx - 4, cy), new Point(cx, cy + 4), new Point(cx + 4, cy)
        });

        e.Handled = true;
    }

    private static void ApplyModalEditingControlTheme(Palette p, Control? control)
    {
        if (control is null) return;
        control.BackColor = p.Input;
        control.ForeColor = p.TextPrimary;

        if (control is ComboBox combo)
        {
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = p.Input;
            combo.ForeColor = p.TextPrimary;
            if (combo.DrawMode != DrawMode.OwnerDrawFixed)
            {
                combo.DrawMode = DrawMode.OwnerDrawFixed;
                combo.DrawItem += (_, e) =>
                {
                    if (e.Index < 0 || e.Index >= combo.Items.Count) return;
                    bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                    using var back = new SolidBrush(selected ? Color.FromArgb(52, Theme.ElectricBlue) : p.Input);
                    e.Graphics.FillRectangle(back, e.Bounds);
                    var text = combo.Items[e.Index]?.ToString() ?? string.Empty;
                    TextRenderer.DrawText(e.Graphics, text, e.Font ?? combo.Font, e.Bounds, p.TextPrimary,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                    e.DrawFocusRectangle();
                };
            }
        }
        else if (control is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.None;
        }
    }

    public static void EnableStatusPills(DataGridView g, params int[] columnIndices)
    {
        var set = columnIndices.ToHashSet();
        g.CellPainting += (_, e) =>
        {
            if (e.RowIndex < 0 || !set.Contains(e.ColumnIndex)) return;
            var txt = e.Value?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(txt)) return;

            bool isDark = g.BackgroundColor.GetBrightness() < 0.5f;
            e.PaintBackground(e.CellBounds, true);

            (Color fg, Color bgFill) = txt switch
            {
                var s when s.Contains("Active") || s.Contains("Open") || s.Contains("Posted") || s.Contains("Paid") || s.Contains("Approved") || s.Contains("On Track") || s == "OK" || s == "Login" || s == "Insert" || s.Contains("Balanced") || s == "Asset" || s == "Revenue" || s == "Synced" || s.Contains("Won") || s.Contains("Converted") || s == "Enabled" || s == "Licensed"
                    => isDark ? (Color.FromArgb(52, 211, 153), Color.FromArgb(34, 52, 211, 153)) : (Color.FromArgb(20, 83, 45), Color.FromArgb(187, 247, 208)),
                var s when s.Contains("Warning") || s.Contains("Draft") || s.Contains("Submitted") || s.Contains("Partial") || s == "Update" || s == "Post" || s == "Info" || s.Contains("Local Ahead") || s.Contains("Diff") || s == "Equity" || s == "Liability" || s == "Unlicensed"
                    => isDark ? (Color.FromArgb(251, 191, 36), Color.FromArgb(34, 251, 191, 36)) : (Color.FromArgb(146, 64, 14), Color.FromArgb(253, 230, 138)),
                var s when s.Contains("Critical") || s.Contains("Locked") || s.Contains("Inactive") || s.Contains("Rejected") || s.Contains("Overdue") || s.Contains("Void") || s.Contains("Exceeded") || s == "Reverse" || s == "UnauthorizedWrite" || s == "Expense" || s.Contains("Offline") || s.Contains("Lost") || s == "Disabled"
                    => isDark ? (Color.FromArgb(248, 113, 113), Color.FromArgb(34, 248, 113, 113)) : (Color.FromArgb(153, 27, 27), Color.FromArgb(254, 202, 202)),
                _ => isDark ? (Theme.BrandLightBlue, Color.FromArgb(34, Theme.BrandLightBlue)) : (Color.FromArgb(30, 64, 175), Color.FromArgb(191, 219, 254))
            };

            var g2 = e.Graphics!;
            g2.SmoothingMode = SmoothingMode.AntiAlias;
            using var f = Theme.UiFont(8.8f, true);
            var measured = TextRenderer.MeasureText(txt, f);
            int pw = Math.Max(68, Math.Min(e.CellBounds.Width - 10, measured.Width + 22));
            int ph = 24;
            var pillRect = new Rectangle(e.CellBounds.X + 10, e.CellBounds.Y + (e.CellBounds.Height - ph) / 2, pw, ph);
            using var path = RoundedPanel.CreateRoundedRect(pillRect, 12);
            using var bg = new SolidBrush(bgFill);
            using var pen = new Pen(isDark ? Color.FromArgb(100, fg) : fg, 1f);
            g2.FillPath(bg, path);
            g2.DrawPath(pen, path);
            TextRenderer.DrawText(g2, txt, f, pillRect, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            e.Handled = true;
        };
    }

    public static RoundedPanel WrapInTableCard(
        Palette p, string title, VectorIconKind icon, Control? toolbar, DataGridView grid,
        Control? emptyState = null)
    {
        var card = Card(p);
        card.Dock = DockStyle.Fill;
        card.Padding = new Padding(Spacing.CardPadding, Spacing.CardPadding, Spacing.CardPadding, Spacing.CardPadding);

        var top = new Panel { Dock = DockStyle.Top, Height = toolbar is null ? 48 : 100, BackColor = Color.Transparent };
        var badge = new IconBadgeControl { Location = new Point(0, 2), Size = new Size(32, 32), IconKind = icon, BadgeBg = Color.FromArgb(28, Theme.ElectricBlue), SymbolColor = Theme.ElectricBlue };
        var lbl = Label(title, p, 11.5f, true); lbl.Location = new Point(42, 7);
        top.Controls.AddRange(new Control[] { badge, lbl });

        if (toolbar is not null)
        {
            toolbar.Dock = DockStyle.Bottom;
            toolbar.Height = Spacing.ActionBar;
            top.Controls.Add(toolbar);
        }

        var body = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        grid.Dock = DockStyle.Fill;
        body.Controls.Add(grid);
        if (emptyState is not null)
        {
            emptyState.Dock = DockStyle.Fill;
            emptyState.Visible = false;
            body.Controls.Add(emptyState);
        }

        card.Controls.Add(body);
        card.Controls.Add(top);
        return card;
    }

    /// <summary>
    /// Friendly zero-row placeholder with a vector icon so empty grids never read
    /// as a broken dark table.
    /// </summary>
    public static RoundedPanel EmptyStateCard(
        Palette p, VectorIconKind icon, string title, string? note = null, Color? tint = null)
    {
        var accent = tint ?? Theme.StatusSuccess;
        var card = Card(p);
        card.Dock = DockStyle.Fill;
        card.Padding = new Padding(28, 28, 28, 28);
        card.CornerGlowColor = accent;

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Color.Transparent
        };

        var badge = new IconBadgeControl
        {
            IconKind = icon,
            Size = new Size(52, 52),
            BadgeBg = Color.FromArgb(30, accent),
            SymbolColor = accent,
            Margin = new Padding(0, 0, 0, 14)
        };
        var heading = new Label
        {
            Text = title,
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new Size(760, 0),
            ForeColor = p.TextPrimary,
            BackColor = Color.Transparent,
            Font = Theme.UiFont(13.5f, true),
            Margin = new Padding(0, 0, 0, 8)
        };
        flow.Controls.Add(badge);
        flow.Controls.Add(heading);

        if (!string.IsNullOrWhiteSpace(note))
        {
            flow.Controls.Add(new Label
            {
                Text = note,
                UseMnemonic = false,
                AutoSize = true,
                MaximumSize = new Size(760, 0),
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                Font = Theme.UiFont(10f),
                Margin = new Padding(0)
            });
        }

        card.Controls.Add(flow);
        return card;
    }

    /// <summary>
    /// Builds the standard titled card shell for screens whose body is richer
    /// than a single grid (for example the database maintenance console).
    /// </summary>
    public static RoundedPanel WrapInContentCard(Palette p, string title, VectorIconKind icon, Control? toolbar, Control content)
    {
        var card = Card(p);
        card.Dock = DockStyle.Fill;
        card.Padding = new Padding(Spacing.CardPadding, Spacing.CardPadding, Spacing.CardPadding, Spacing.CardPadding);

        var top = new Panel { Dock = DockStyle.Top, Height = toolbar is null ? 48 : 100, BackColor = Color.Transparent };
        var badge = new IconBadgeControl { Location = new Point(0, 2), Size = new Size(32, 32), IconKind = icon, BadgeBg = Color.FromArgb(28, Theme.ElectricBlue), SymbolColor = Theme.ElectricBlue };
        var lbl = Label(title, p, 11.5f, true); lbl.Location = new Point(42, 7);
        top.Controls.AddRange(new Control[] { badge, lbl });

        if (toolbar is not null)
        {
            toolbar.Dock = DockStyle.Bottom;
            toolbar.Height = Spacing.ActionBar;
            top.Controls.Add(toolbar);
        }

        content.Dock = DockStyle.Fill;
        card.Controls.Add(content);
        card.Controls.Add(top);
        return card;
    }

    public static RoundedPanel Card(Palette p) => new()
    {
        BackColor = p.Surface, BorderColor = p.Border,
        TopHighlightColor = p.IsDark ? Color.FromArgb(52, 68, 102) : Color.FromArgb(226, 232, 240),
        Radius = 18
    };

    public static (Form Dialog, RoundedPanel Body) CreateModal(
        string title, int width, int height, Palette p,
        VectorIconKind icon = VectorIconKind.Sliders, int margin = 22)
    {
        var dlg = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(width, height),
            BackColor = p.Canvas,
            ShowInTaskbar = false
        };

        var outer = Card(p);
        outer.Dock = DockStyle.Fill;
        outer.CornerGlowColor = Theme.ElectricBlue;
        outer.Padding = new Padding(margin, 10, margin, 18);

        var header = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Color.Transparent };
        header.Paint += (_, e) => { using var pen = new Pen(p.Border); e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1); };
        var badge = new IconBadgeControl { Location = new Point(0, 10), Size = new Size(30, 30), IconKind = icon, BadgeBg = Color.FromArgb(30, Theme.ElectricBlue), SymbolColor = Theme.ElectricBlue };
        var lbl = Label(title, p, 11.5f, true);
        lbl.AutoSize = false;
        lbl.AutoEllipsis = true;
        lbl.TextAlign = ContentAlignment.MiddleLeft;
        lbl.Location = new Point(40, 12);
        lbl.Size = new Size(Math.Max(120, width - margin * 2 - 40 - 46), 28);
        var btnClose = OutlineButton("✕", p, 32, 28);
        btnClose.Location = new Point(Math.Max(0, width - margin * 2 - 36), 11);
        header.Resize += (_, _) => btnClose.Location = new Point(header.Width - 36, 11);
        btnClose.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

        Point dragStart = Point.Empty;
        header.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) dragStart = e.Location; };
        header.MouseMove += (_, e) => { if (e.Button == MouseButtons.Left) dlg.Location = new Point(dlg.Left + e.X - dragStart.X, dlg.Top + e.Y - dragStart.Y); };

        header.Controls.AddRange(new Control[] { badge, lbl, btnClose });
        var body = new RoundedPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Radius = 0, Padding = new Padding(0, 12, 0, 0) };
        outer.Controls.Add(body);
        outer.Controls.Add(header);
        dlg.Controls.Add(outer);
        return (dlg, body);
    }

    public static bool Confirm(string title, string message) => ShowDarkModal(title, message, true, Theme.StatusDanger) == DialogResult.Yes;
    public static void Info(string message) => ShowDarkModal("FinLedger", message, false, Theme.ElectricBlue);
    public static void Error(string message, string title = "Validation Notice")
    {
        var hint = message switch
        {
            var m when m.Contains("Locked") => "\n\nWhere to go: SuperAdmin → Fiscal Periods (or pick an Open period date).",
            var m when m.Contains("balance") => "\n\nWhere to go: Ensure Total Debit equals Total Credit before posting.",
            var m when m.Contains("remaining") => "\n\nWhere to go: Check Invoices (AR) / Vendor Bills (AP) for the exact Remaining Balance.",
            var m when m.Contains("locked after 5") => "\n\nWhere to go: SuperAdmin → Users & Roles → Unlock Account.",
            _ => ""
        };
        ShowDarkModal(title, message + hint, false, Theme.StatusWarning);
    }

    private static DialogResult ShowDarkModal(string title, string message, bool isConfirm, Color accent)
    {
        var p = Theme.GetPalette(true);
        using var dlg = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterParent,
            Size = new Size(520, 240), BackColor = p.Canvas, ShowInTaskbar = false
        };
        var card = Card(p); card.Dock = DockStyle.Fill; card.CornerGlowColor = accent;
        var badge = new IconBadgeControl { Location = new Point(22, 22), Size = new Size(36, 36), IconKind = isConfirm ? VectorIconKind.Alert : VectorIconKind.Check, BadgeBg = Color.FromArgb(35, accent), SymbolColor = accent };
        var lblT = Label(title, p, 12f, true); lblT.Location = new Point(70, 26);
        var lblM = new Label { Text = message, UseMnemonic = false, ForeColor = p.TextSecondary, BackColor = Color.Transparent, Font = Theme.UiFont(9.5f), Location = new Point(24, 74), Size = new Size(468, 86) };
        var btnOk = Button(isConfirm ? "Confirm" : "OK", accent, Color.White, 108, 36);
        btnOk.Location = new Point(386, 182);
        btnOk.Click += (_, _) => { dlg.DialogResult = isConfirm ? DialogResult.Yes : DialogResult.OK; dlg.Close(); };
        card.Controls.AddRange(new Control[] { badge, lblT, lblM, btnOk });
        if (isConfirm)
        {
            var btnCancel = OutlineButton("Cancel", p, 96, 36);
            btnCancel.Location = new Point(280, 182);
            btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.No; dlg.Close(); };
            card.Controls.Add(btnCancel);
        }
        dlg.Controls.Add(card);
        return dlg.ShowDialog();
    }
}




