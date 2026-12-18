using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FinLedger.Desktop.UI;

public class RoundedPanel : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; } = 18;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? TopHighlightColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? GradientStart { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? GradientEnd { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? CornerGlowColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowDiagonalDecor { get; set; }

    public RoundedPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 12 || Height < 12) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = CreateRoundedRect(rect, Radius);

        if (GradientStart.HasValue && GradientEnd.HasValue)
        {
            using var lgb = new LinearGradientBrush(rect, GradientStart.Value, GradientEnd.Value, 135f);
            g.FillPath(lgb, path);
        }
        else
        {
            using var bg = new SolidBrush(BackColor);
            g.FillPath(bg, path);
        }

        if (CornerGlowColor.HasValue)
        {
            g.SetClip(path);
            using var glowPath = new GraphicsPath();
            glowPath.AddEllipse(Width - 190, -70, 260, 220);
            using var pgb = new PathGradientBrush(glowPath)
            {
                CenterColor = Color.FromArgb(60, CornerGlowColor.Value),
                SurroundColors = new[] { Color.Transparent }
            };
            g.FillPath(pgb, glowPath);
            g.ResetClip();
        }

        if (ShowDiagonalDecor)
        {
            g.SetClip(path);
            using var orb = new GraphicsPath();
            orb.AddEllipse(Width - 170, -40, 240, 210);
            using var pgb = new PathGradientBrush(orb)
            {
                CenterColor = Color.FromArgb(95, Theme.BrandLightBlue),
                SurroundColors = new[] { Color.Transparent }
            };
            g.FillPath(pgb, orb);
            g.ResetClip();
        }

        if (BorderColor.HasValue)
        {
            var topCol = TopHighlightColor ?? ControlPaint.Light(BorderColor.Value, 0.25f);
            using var borderBrush = new LinearGradientBrush(rect, topCol, BorderColor.Value, 90f);
            using var pen = new Pen(borderBrush, 1.1f);
            g.DrawPath(pen, path);
        }
    }

    public static GraphicsPath CreateRoundedRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public static class VectorIconPainter
{
    public static void Draw(Graphics g, VectorIconKind kind, Color color, int x, int y, int size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var br = new SolidBrush(color);
        int s = size;
        switch (kind)
        {
            case VectorIconKind.Dashboard:
                g.DrawRectangle(pen, x, y, s / 2 - 1, s / 2 - 1);
                g.DrawRectangle(pen, x + s / 2 + 1, y, s / 2 - 1, s / 2 - 1);
                g.DrawRectangle(pen, x, y + s / 2 + 1, s / 2 - 1, s / 2 - 1);
                g.DrawRectangle(pen, x + s / 2 + 1, y + s / 2 + 1, s / 2 - 1, s / 2 - 1);
                break;
            case VectorIconKind.Users:
                g.DrawEllipse(pen, x + s * 0.28f, y + 1, s * 0.44f, s * 0.44f);
                g.DrawArc(pen, x + 1, y + s * 0.52f, s - 2, s * 0.65f, 180, 180);
                break;
            case VectorIconKind.Shield:
                g.DrawPolygon(pen, new[] { new PointF(x + s / 2f, y + 1), new PointF(x + s - 2, y + s * 0.25f), new PointF(x + s * 0.8f, y + s * 0.72f), new PointF(x + s / 2f, y + s - 1), new PointF(x + s * 0.2f, y + s * 0.72f), new PointF(x + 2, y + s * 0.25f) });
                break;
            case VectorIconKind.Lock:
                g.DrawArc(pen, x + s * 0.25f, y + 1, s * 0.5f, s * 0.45f, 180, 180);
                g.DrawRectangle(pen, x + 2, y + s * 0.4f, s - 4, s * 0.52f);
                break;
            case VectorIconKind.Bell:
                g.DrawArc(pen, x + 2, y + 2, s - 4, s * 0.7f, 180, 180);
                g.DrawLine(pen, x + 1, y + s * 0.72f, x + s - 1, y + s * 0.72f);
                g.FillEllipse(br, x + s * 0.42f, y + s * 0.8f, 3, 3);
                break;
            case VectorIconKind.Target:
                g.DrawEllipse(pen, x + 1, y + 1, s - 2, s - 2);
                g.DrawEllipse(pen, x + s * 0.28f, y + s * 0.28f, s * 0.44f, s * 0.44f);
                g.FillEllipse(br, x + s * 0.44f, y + s * 0.44f, 3, 3);
                break;
            case VectorIconKind.TrendUp:
                g.DrawLines(pen, new[] { new PointF(x + 1, y + s * 0.75f), new PointF(x + s * 0.4f, y + s * 0.45f), new PointF(x + s * 0.65f, y + s * 0.6f), new PointF(x + s - 1, y + s * 0.2f) });
                break;
            case VectorIconKind.Chart:
                g.DrawLine(pen, x + 2, y + s - 2, x + s - 2, y + s - 2);
                g.FillRectangle(br, x + 3, y + s * 0.55f, 3, s * 0.35f);
                g.FillRectangle(br, x + s * 0.42f, y + s * 0.3f, 3, s * 0.6f);
                g.FillRectangle(br, x + s * 0.72f, y + s * 0.15f, 3, s * 0.75f);
                break;
            case VectorIconKind.Building:
                g.DrawRectangle(pen, x + 2, y + 2, s - 4, s - 4);
                g.DrawLine(pen, x + 5, y + 6, x + 6, y + 6); g.DrawLine(pen, x + s - 6, y + 6, x + s - 5, y + 6);
                g.DrawLine(pen, x + 5, y + 10, x + 6, y + 10); g.DrawLine(pen, x + s - 6, y + 10, x + s - 5, y + 10);
                break;
            case VectorIconKind.Calendar:
                g.DrawRectangle(pen, x + 1, y + 3, s - 2, s - 4);
                g.DrawLine(pen, x + 1, y + 7, x + s - 1, y + 7);
                break;
            case VectorIconKind.Check:
                g.DrawLines(pen, new[] { new PointF(x + 2, y + s * 0.55f), new PointF(x + s * 0.42f, y + s * 0.8f), new PointF(x + s - 2, y + s * 0.22f) });
                break;
            case VectorIconKind.Alert:
                g.DrawPolygon(pen, new[] { new PointF(x + s / 2f, y + 1), new PointF(x + s - 1, y + s - 2), new PointF(x + 1, y + s - 2) });
                g.DrawLine(pen, x + s / 2f, y + s * 0.4f, x + s / 2f, y + s * 0.68f);
                break;
            case VectorIconKind.Scale:
                g.DrawLine(pen, x + s / 2f, y + 2, x + s / 2f, y + s - 2);
                g.DrawLine(pen, x + 2, y + 5, x + s - 2, y + 5);
                g.DrawLine(pen, x + 3, y + s - 2, x + s - 3, y + s - 2);
                break;
            case VectorIconKind.Book:
            case VectorIconKind.Document:
            case VectorIconKind.Receipt:
                g.DrawRectangle(pen, x + 2, y + 1, s - 4, s - 2);
                g.DrawLine(pen, x + 5, y + 5, x + s - 5, y + 5);
                g.DrawLine(pen, x + 5, y + 9, x + s - 5, y + 9);
                break;
            case VectorIconKind.Percent:
                g.DrawLine(pen, x + 2, y + s - 2, x + s - 2, y + 2);
                g.DrawEllipse(pen, x + 2, y + 2, 4, 4);
                g.DrawEllipse(pen, x + s - 6, y + s - 6, 4, 4);
                break;
                        case VectorIconKind.Key:
                g.DrawEllipse(pen, x + 1, y + s * 0.25f, s * 0.45f, s * 0.45f);
                g.DrawLine(pen, x + s * 0.45f, y + s * 0.48f, x + s - 1, y + s * 0.48f);
                g.DrawLine(pen, x + s - 3, y + s * 0.48f, x + s - 3, y + s * 0.72f);
                break;
            case VectorIconKind.Sliders:
                g.DrawLine(pen, x + 2, y + s * 0.3f, x + s - 2, y + s * 0.3f);
                g.DrawLine(pen, x + 2, y + s * 0.7f, x + s - 2, y + s * 0.7f);
                g.FillEllipse(br, x + s * 0.55f, y + s * 0.18f, 4, 4);
                g.FillEllipse(br, x + s * 0.25f, y + s * 0.58f, 4, 4);
                break;
            case VectorIconKind.Plus:
                g.DrawLine(pen, x + s / 2f, y + 2, x + s / 2f, y + s - 2);
                g.DrawLine(pen, x + 2, y + s / 2f, x + s - 2, y + s / 2f);
                break;
            case VectorIconKind.Edit:
                g.DrawLines(pen, new[]
                {
                    new PointF(x + 2, y + s - 3), new PointF(x + 4, y + s * 0.62f),
                    new PointF(x + s * 0.68f, y + 2), new PointF(x + s - 2, y + s * 0.3f),
                    new PointF(x + s * 0.36f, y + s - 4), new PointF(x + 2, y + s - 3)
                });
                g.DrawLine(pen, x + 4, y + s * 0.62f, x + s * 0.36f, y + s - 4);
                break;
            case VectorIconKind.Trash:
                g.DrawLine(pen, x + 3, y + 4, x + s - 2, y + 4);
                g.DrawLine(pen, x + s * 0.4f, y + 2, x + s * 0.6f, y + 2);
                g.DrawLines(pen, new[]
                {
                    new PointF(x + 4, y + 6), new PointF(x + 5, y + s - 2),
                    new PointF(x + s - 4, y + s - 2), new PointF(x + s - 3, y + 6)
                });
                g.DrawLine(pen, x + s * 0.46f, y + 8, x + s * 0.44f, y + s - 5);
                g.DrawLine(pen, x + s * 0.64f, y + 8, x + s * 0.66f, y + s - 5);
                break;
            case VectorIconKind.Power:
                g.DrawArc(pen, x + 2, y + 2, s - 4, s - 4, -50, 280);
                g.DrawLine(pen, x + s / 2f, y + 1, x + s / 2f, y + s * 0.5f);
                break;
            default:
                using (var f = Theme.UiFont(s * 0.72f, true))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString("₱", f, br, new RectangleF(x, y, s, s), sf);
                break;
        }
    }
}

public class IconBadgeControl : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BadgeBg { get; set; } = Color.FromArgb(40, 157, 195, 230);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color SymbolColor { get; set; } = Color.FromArgb(157, 195, 230);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public VectorIconKind IconKind { get; set; } = VectorIconKind.Coins;

    public IconBadgeControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(38, 38);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 10 || Height < 10) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundedPanel.CreateRoundedRect(new Rectangle(1, 1, Width - 3, Height - 3), 11);
        using var bg = new SolidBrush(BadgeBg);
        g.FillPath(bg, path);
        using var pen = new Pen(Color.FromArgb(65, SymbolColor), 1f);
        g.DrawPath(pen, path);
        int pad = Width / 4;
        VectorIconPainter.Draw(g, IconKind, SymbolColor, pad, pad, Width - pad * 2);
    }
}

public class AreaWaveChartControl : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string[] Labels { get; set; } = new[] { "Q1 26", "Q2 26", "Q3 26", "Q4 26", "Q1 27*" };
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float[] Values { get; set; } = new[] { 380000f, 400000f, 430000f, 460000f, 485000f };
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color WaveColor { get; set; } = Color.FromArgb(99, 102, 241);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TextColor { get; set; } = Color.Gray;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GridColor { get; set; } = Color.FromArgb(35, 148, 163, 184);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float? CapValue { get; set; }

    public AreaWaveChartControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Values.Length < 2 || Width < 120 || Height < 80) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int padL = 56, padR = 26, padT = 32, padB = 26;
        int w = Width - padL - padR, h = Height - padT - padB;
        float max = Math.Max(1f, Math.Max(Values.Max(), CapValue ?? 0f) * 1.15f);
        float min = Math.Max(0f, Values.Min() * 0.72f);

        using var gridPen = new Pen(GridColor, 1f) { DashStyle = DashStyle.Dot };
        using var txtBrush = new SolidBrush(TextColor);
        using var font = Theme.UiFont(8f);

        for (int i = 0; i <= 3; i++)
        {
            int y = padT + h - (h * i / 3);
            g.DrawLine(gridPen, padL, y, padL + w, y);
            float v = min + (max - min) * (i / 3f);
            g.DrawString(v >= 1000 ? $"₱{v / 1000f:N0}k" : $"₱{v:N0}", font, txtBrush, 2, y - 7);
        }

        var pts = new PointF[Values.Length];
        for (int i = 0; i < Values.Length; i++)
        {
            float px = padL + w * (i / (float)(Values.Length - 1));
            float py = padT + h - ((Values[i] - min) / Math.Max(1f, max - min)) * h;
            pts[i] = new PointF(px, py);
            if (i < Labels.Length) g.DrawString(Labels[i], font, txtBrush, px - 18, padT + h + 6);
        }

        // Translucent gradient area under wave (Image 2 & 4 signature)
        using var areaPath = new GraphicsPath();
        areaPath.AddCurve(pts, 0.35f);
        areaPath.AddLine(pts[^1].X, padT + h, pts[0].X, padT + h);
        areaPath.CloseFigure();
        using (var areaBrush = new LinearGradientBrush(new Rectangle(0, padT, Width, h), Color.FromArgb(95, WaveColor), Color.FromArgb(0, WaveColor), 90f))
            g.FillPath(areaBrush, areaPath);

        if (CapValue.HasValue)
        {
            float cy = padT + h - ((CapValue.Value - min) / Math.Max(1f, max - min)) * h;
            using var capPen = new Pen(Theme.StatusDanger, 1.4f) { DashStyle = DashStyle.Dash };
            g.DrawLine(capPen, padL, cy, padL + w, cy);
        }

        using var wavePen = new Pen(WaveColor, 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawCurve(wavePen, pts, 0.35f);

        // Glowing node + floating pill callout on last point
        var last = pts[^1];
        using var halo = new SolidBrush(Color.FromArgb(70, WaveColor));
        g.FillEllipse(halo, last.X - 9, last.Y - 9, 18, 18);
        using var core = new SolidBrush(WaveColor);
        g.FillEllipse(core, last.X - 5, last.Y - 5, 10, 10);
        g.FillEllipse(Brushes.White, last.X - 2.5f, last.Y - 2.5f, 5, 5);

        string pillTxt = $"₱{Values[^1]:N0}";
        var pillRect = new Rectangle((int)Math.Min(Width - 88, last.X - 38), (int)Math.Max(2, last.Y - 30), 82, 22);
        using var pillPath = RoundedPanel.CreateRoundedRect(pillRect, 11);
        using var pillBg = new SolidBrush(WaveColor);
        g.FillPath(pillBg, pillPath);
        using var pFont = Theme.UiFont(8f, true);
        TextRenderer.DrawText(g, pillTxt, pFont, pillRect, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public class DonutGaugeControl : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Percent { get; set; } = 75f;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color RingColor { get; set; } = Color.FromArgb(99, 102, 241);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color RingEndColor { get; set; } = Color.FromArgb(59, 130, 246);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TrackColor { get; set; } = Color.FromArgb(40, 148, 163, 184);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Caption { get; set; } = "Metric";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ValueLabel { get; set; } = "75%";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ValueTextColor { get; set; } = Color.White;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CaptionTextColor { get; set; } = Color.Gray;

    public DonutGaugeControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(175, 68);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 80 || Height < 50) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        int d = 48;
        var arcRect = new Rectangle(6, (Height - d) / 2, d, d);
        using var trackPen = new Pen(TrackColor, 6f);
        g.DrawEllipse(trackPen, arcRect);
        float sweep = Math.Clamp(Percent, 0f, 100f) * 3.6f;
        if (sweep > 1f)
        {
            using var lgb = new LinearGradientBrush(arcRect, RingColor, RingEndColor, 45f);
            using var ringPen = new Pen(lgb, 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(ringPen, arcRect, -90f, sweep);
        }
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var pctFont = Theme.UiFont(8.5f, true);
        using var valBr = new SolidBrush(ValueTextColor);
        g.DrawString($"{Percent:N0}%", pctFont, valBr, arcRect, sf);

        using var capFont = Theme.UiFont(8f);
        using var capBr = new SolidBrush(CaptionTextColor);
        g.DrawString(Caption, capFont, capBr, 64, 14);
        using var valFont = Theme.UiFont(12f, true);
        g.DrawString(ValueLabel, valFont, valBr, 64, 30);
    }
}

public class ModernButton : Control, IButtonControl
{
    private bool _hovered;
    private bool _pressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; } = 10;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = Theme.BrandNavy;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? GradientEndColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color HoverColor { get; set; } = Color.FromArgb(42, 74, 130);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderColor { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DialogResult DialogResult { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public VectorIconKind? IconKind { get; set; }

    public ModernButton()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        ForeColor = Color.White;
        Font = Theme.UiFont(10f, true);
        Cursor = Cursors.Hand;
        Size = new Size(130, 38);
    }

    /// <summary>
    /// Greedy single-line fitter. The button never truncates its own caption:
    /// it shrinks by half-point steps until the whole label fits, and only then
    /// falls back to the normal font with ellipsis.
    /// </summary>
    private static Font FontThatFits(string text, Font font, int maxWidth)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        float size = font.SizeInPoints;
        while (size > 8.5f)
        {
            var probe = new Font(font.FontFamily, size, font.Style, GraphicsUnit.Point);
            bool fits = TextRenderer.MeasureText(text, probe, new Size(int.MaxValue, 200), flags).Width <= maxWidth;
            if (fits) return probe;
            probe.Dispose();
            size -= 0.5f;
        }
        return new Font(font.FontFamily, 8.5f, font.Style, GraphicsUnit.Point);
    }

    public void NotifyDefault(bool value) => Invalidate();
    public void PerformClick() => OnClick(EventArgs.Empty);

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Enter or Keys.Space) PerformClick(); base.OnKeyDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 8 || Height < 8) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = RoundedPanel.CreateRoundedRect(rect, Radius);

        var bg = !Enabled ? Color.FromArgb(110, FillColor)
            : _pressed ? ControlPaint.Dark(FillColor, 0.12f)
            : _hovered ? HoverColor
            : FillColor;

        if (GradientEndColor.HasValue && !_hovered && Enabled)
        {
            using var lgb = new LinearGradientBrush(rect, bg, GradientEndColor.Value, 45f);
            g.FillPath(lgb, path);
        }
        else
        {
            using var br = new SolidBrush(bg);
            g.FillPath(br, path);
        }

        if (BorderColor.HasValue)
        {
            using var pen = new Pen(_hovered ? Theme.BrandLightBlue : BorderColor.Value, 1f);
            g.DrawPath(pen, path);
        }

        var textColor = Enabled ? ForeColor : Color.FromArgb(170, ForeColor);
        const int iconSize = 14;
        const int iconGap = 8;
        const int sidePadding = 10;
        int available = Math.Max(20, Width - sidePadding * 2);
        const TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        var measured = TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, Height), measureFlags);
        Font? fitted = null;
        Font drawFont = Font;
        if (measured.Width + (IconKind.HasValue ? iconSize + iconGap : 0) > available)
        {
            fitted = FontThatFits(Text, Font, available);
            drawFont = fitted;
            measured = TextRenderer.MeasureText(g, Text, drawFont, new Size(int.MaxValue, Height), measureFlags);
        }

        try
        {
            int totalWidth = (IconKind.HasValue ? iconSize + iconGap : 0) + measured.Width;
            if (IconKind.HasValue && Width > 56 && totalWidth <= Width - 12)
            {
                // Keep icon + label visually centred as one balanced unit.
                int startX = Math.Max(8, (Width - totalWidth) / 2);
                VectorIconPainter.Draw(g, IconKind.Value, textColor, startX, (Height - iconSize) / 2, iconSize);
                var textRect = new Rectangle(startX + iconSize + iconGap, 0, Width - (startX + iconSize + iconGap) - sidePadding, Height);
                TextRenderer.DrawText(g, Text, drawFont, textRect, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
            else
            {
                var textRect = new Rectangle(sidePadding, 0, Width - sidePadding * 2, Height);
                TextRenderer.DrawText(g, Text, drawFont, textRect, textColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }
        finally
        {
            fitted?.Dispose();
        }
    }
}

public class SidebarNavButton : Control
{
    private bool _hovered;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public VectorIconKind IconKind { get; set; } = VectorIconKind.Dashboard;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsActive { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Collapsed { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color AccentColor { get; set; } = Theme.BrandLightBlue;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ActiveTextColor { get; set; } = Color.White;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color InactiveTextColor { get; set; } = Color.FromArgb(155, 175, 200);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsDarkTheme { get; set; } = true;

    public SidebarNavButton()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
        Font = Theme.UiFont(10f);
        Cursor = Cursors.Hand;
        Size = new Size(216, 42);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 12 || Height < 12) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;

        if (IsActive)
        {
            var r = new Rectangle(4, 2, Width - 8, Height - 4);
            using var path = RoundedPanel.CreateRoundedRect(r, 11);
            using var lgb = new LinearGradientBrush(r, Color.FromArgb(72, AccentColor), Color.FromArgb(18, AccentColor), 0f);
            g.FillPath(lgb, path);
            using var border = new Pen(Color.FromArgb(90, AccentColor), 1f);
            g.DrawPath(border, path);
        }
        else if (_hovered)
        {
            var r = new Rectangle(4, 2, Width - 8, Height - 4);
            using var path = RoundedPanel.CreateRoundedRect(r, 11);
            using var pill = new SolidBrush(IsDarkTheme ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(14, 15, 23, 42));
            g.FillPath(pill, path);
        }

        var iconColor = IsActive ? AccentColor : (_hovered ? ActiveTextColor : InactiveTextColor);
        VectorIconPainter.Draw(g, IconKind, iconColor, Collapsed ? (Width - 15) / 2 : 16, (Height - 15) / 2, 15);

        if (!Collapsed)
        {
            const TextFormatFlags textFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                              TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            var textRect = new Rectangle(42, 0, Width - 46, Height);
            float size = Font.SizeInPoints + (IsActive ? 0.2f : 0f);
            var style = IsActive ? FontStyle.Bold : FontStyle.Regular;
            var f = new Font(Font.FontFamily, size, style, GraphicsUnit.Point);
            while (size > 8.5f &&
                   TextRenderer.MeasureText(g, Text, f, new Size(int.MaxValue, Height), textFlags).Width > textRect.Width)
            {
                f.Dispose();
                size -= 0.5f;
                f = new Font(Font.FontFamily, size, style, GraphicsUnit.Point);
            }
            try
            {
                TextRenderer.DrawText(g, Text, f, textRect,
                    IsActive ? ActiveTextColor : (_hovered ? ActiveTextColor : InactiveTextColor), textFlags);
            }
            finally
            {
                f.Dispose();
            }
        }
    }
}


/// <summary>
/// Sidebar section caption that shrinks its font instead of clipping long
/// module names. Used by the catalog-grouped navigation shell.
/// </summary>
public class SidebarSectionLabel : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CaptionColor { get; set; } = Color.FromArgb(148, 163, 184);

    public SidebarSectionLabel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
        Font = Theme.UiFont(8.2f, true);
        Size = new Size(216, 26);
        Margin = new Padding(6, 10, 0, 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 24 || Height < 12) return;

        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                      TextFormatFlags.SingleLine;
        float size = Font.SizeInPoints;
        var probe = new Font(Font.FontFamily, size, Font.Style, GraphicsUnit.Point);
        int textWidth = TextRenderer.MeasureText(e.Graphics, Text, probe,
            new Size(int.MaxValue, Height), flags).Width;
        while (size > 8.5f && textWidth > Width - 20)
        {
            probe.Dispose();
            size -= 0.5f;
            probe = new Font(Font.FontFamily, size, Font.Style, GraphicsUnit.Point);
            textWidth = TextRenderer.MeasureText(e.Graphics, Text, probe,
                new Size(int.MaxValue, Height), flags).Width;
        }

        try
        {
            TextRenderer.DrawText(e.Graphics, Text, probe,
                new Rectangle(12, 0, Width - 20, Height), CaptionColor, flags);
        }
        finally
        {
            probe.Dispose();
        }
    }
}

public class ModernTextBox : RoundedPanel
{
    private readonly TextBox _tb = new();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => _tb.Text; set => _tb.Text = value ?? string.Empty; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PlaceholderText { get => _tb.PlaceholderText; set => _tb.PlaceholderText = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly { get => _tb.ReadOnly; set => _tb.ReadOnly = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseSystemPasswordChar { get => _tb.UseSystemPasswordChar; set => _tb.UseSystemPasswordChar = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Multiline { get => _tb.Multiline; set => _tb.Multiline = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BaseBorderColor { get; set; }

    public new event EventHandler? TextChanged;

    public ModernTextBox(Palette p, int width = 220)
        : this(p, width, 36, false)
    {
    }

    public ModernTextBox(Palette p, int width, int height, bool multiline)
    {
        Radius = 9;
        Size = new Size(width, height);
        BackColor = p.Input;
        BaseBorderColor = p.Border;
        BorderColor = p.Border;
        Padding = multiline ? new Padding(11, 8, 11, 8) : new Padding(11, 8, 11, 6);

        _tb.Dock = DockStyle.Fill;
        _tb.BorderStyle = BorderStyle.None;
        _tb.BackColor = p.Input;
        _tb.ForeColor = p.TextPrimary;
        _tb.Font = Theme.UiFont(10.2f);
        _tb.Multiline = multiline;
        if (multiline)
        {
            _tb.AcceptsReturn = true;
            _tb.ScrollBars = ScrollBars.Vertical;
        }
        _tb.TextChanged += (s, e) => TextChanged?.Invoke(this, e);
        _tb.Enter += (_, _) => { BorderColor = Theme.ElectricBlue; Invalidate(); };
        _tb.Leave += (_, _) => { BorderColor = BaseBorderColor; Invalidate(); };
        Controls.Add(_tb);
    }

    public new void Focus() => _tb.Focus();
}

public class ModernSelect : RoundedPanel
{
    private readonly List<string> _items = new();
    private int _selectedIndex = -1;
    private bool _hovered;
    private readonly Palette _p;

    public class ItemCollection
    {
        private readonly ModernSelect _owner;
        public ItemCollection(ModernSelect owner) => _owner = owner;
        public void Add(object item) => _owner.AddItem(item?.ToString() ?? "");
        public void AddRange(IEnumerable<string> items) { foreach (var i in items) Add(i); }
        public void Clear() { _owner._items.Clear(); _owner._selectedIndex = -1; _owner.Invalidate(); }
        public int Count => _owner._items.Count;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ItemCollection Items { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value >= -1 && value < _items.Count && _selectedIndex != value)
            {
                _selectedIndex = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem
    {
        get => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
        set { if (value is not null) { var idx = _items.IndexOf(value.ToString()!); if (idx >= 0) SelectedIndex = idx; } }
    }

    public event EventHandler? SelectedIndexChanged;

    public ModernSelect(Palette p, int width = 220)
    {
        _p = p;
        Items = new ItemCollection(this);
        Radius = 9;
        Size = new Size(width, 36);
        BackColor = p.Input;
        BorderColor = p.Border;
        Cursor = Cursors.Hand;

        MouseEnter += (_, _) => { _hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { _hovered = false; Invalidate(); };
        Click += (_, _) => OpenMenu();
    }

    private void AddItem(string item) { _items.Add(item); Invalidate(); }

    private void OpenMenu()
    {
        if (_items.Count == 0) return;
        var menu = new ContextMenuStrip
        {
            BackColor = _p.Elevated,
            ForeColor = _p.TextPrimary,
            ShowImageMargin = false,
            Font = Theme.UiFont(10f),
            MinimumSize = new Size(Width, 0)
        };
        for (int i = 0; i < _items.Count; i++)
        {
            int idx = i;
            var mi = new ToolStripMenuItem(_items[i])
            {
                BackColor = idx == _selectedIndex ? Theme.BrandNavy : _p.Elevated,
                ForeColor = idx == _selectedIndex ? Color.White : _p.TextPrimary,
                Padding = new Padding(8, 5, 8, 5)
            };
            mi.Click += (_, _) => SelectedIndex = idx;
            menu.Items.Add(mi);
        }
        menu.Show(this, new Point(0, Height + 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        BorderColor = _hovered ? Theme.ElectricBlue : _p.Border;
        base.OnPaint(e);
        if (Width < 30 || Height < 14) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var txt = SelectedItem?.ToString() ?? "Select...";
        var textRect = new Rectangle(12, 0, Width - 36, Height);
        using var f = Theme.UiFont(10f);
        TextRenderer.DrawText(g, txt, f, textRect, SelectedItem is null ? _p.TextMuted : _p.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        // Draw crisp chevron arrow
        using var pen = new Pen(_p.TextSecondary, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int cx = Width - 18, cy = Height / 2 - 2;
        g.DrawLines(pen, new[] { new Point(cx - 4, cy), new Point(cx, cy + 4), new Point(cx + 4, cy) });
    }
}

public class ModernNumberBox : RoundedPanel
{
    private readonly TextBox _tb = new();
    private decimal _max = 999999999m;
    private int _decimals = 2;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum { get => _max; set => _max = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int DecimalPlaces { get => _decimals; set { _decimals = value; Value = Value; } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => decimal.TryParse(_tb.Text.Replace(",", ""), out var v) ? Math.Clamp(v, 0m, _max) : 0m;
        set => _tb.Text = Math.Clamp(value, 0m, _max).ToString($"F{_decimals}");
    }

    public ModernNumberBox(Palette p, int width = 180)
    {
        Radius = 9;
        Size = new Size(width, 36);
        BackColor = p.Input;
        BorderColor = p.Border;
        Padding = new Padding(11, 8, 11, 6);

        _tb.Dock = DockStyle.Fill;
        _tb.BorderStyle = BorderStyle.None;
        _tb.BackColor = p.Input;
        _tb.ForeColor = p.TextPrimary;
        _tb.Font = Theme.UiFont(10f);
        _tb.TextAlign = HorizontalAlignment.Right;
        _tb.Text = "0.00";
        _tb.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && (e.KeyChar != '.' || _tb.Text.Contains('.')))
                e.Handled = true;
        };
        _tb.Enter += (_, _) => { BorderColor = Theme.ElectricBlue; Invalidate(); };
        _tb.Leave += (_, _) => { BorderColor = p.Border; Value = Value; Invalidate(); };
        Controls.Add(_tb);
    }
}

public class ModernDateBox : RoundedPanel
{
    private readonly TextBox _tb = new();
    private DateTime _value = DateTime.Today;
    private readonly Palette _p;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DateTime Value
    {
        get => DateTime.TryParse(_tb.Text, out var dt) ? dt : _value;
        set { _value = value; _tb.Text = value.ToString("yyyy-MM-dd"); ValueChanged?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? ValueChanged;

    public ModernDateBox(Palette p, int width = 170)
    {
        _p = p;
        Radius = 9;
        Size = new Size(width, 36);
        BackColor = p.Input;
        BorderColor = p.Border;
        Padding = new Padding(12, 8, 38, 6);

        _tb.Dock = DockStyle.Fill;
        _tb.BorderStyle = BorderStyle.None;
        _tb.BackColor = p.Input;
        _tb.ForeColor = p.TextPrimary;
        _tb.Font = Theme.UiFont(10.2f);
        _tb.Text = _value.ToString("yyyy-MM-dd");
        _tb.Leave += (_, _) => { if (DateTime.TryParse(_tb.Text, out var d)) Value = d; else _tb.Text = _value.ToString("yyyy-MM-dd"); BorderColor = p.Border; Invalidate(); };
        _tb.Enter += (_, _) => { BorderColor = Theme.ElectricBlue; Invalidate(); };

        var btnCal = new Panel { Size = new Size(28, 28), Cursor = Cursors.Hand, BackColor = Color.Transparent };
        // Position the icon immediately as well as on resize. Field controls in
        // modal dialogs are created at their final size, so a resize event never
        // fires after construction; without this the icon stayed at (0,0) and
        // overlapped the date digits.
        void PlaceCalendarButton() =>
            btnCal.Location = new Point(Width - btnCal.Width - 4, (Height - btnCal.Height) / 2);
        Resize += (_, _) => PlaceCalendarButton();
        PlaceCalendarButton();
        btnCal.Paint += (_, e) => VectorIconPainter.Draw(e.Graphics, VectorIconKind.Calendar, _p.TextSecondary, 6, 6, 15);
        btnCal.Click += (_, _) => OpenCalendar();

        Controls.Add(_tb);
        Controls.Add(btnCal);
    }

    private void OpenCalendar()
    {
        // A real popup window is used instead of a ToolStripDropDown. The old
        // drop-down could be clipped by the modal body and appear underneath the
        // date field, so the calendar was effectively invisible. Owning a
        // borderless form keeps it above the dialog, themes it with the palette
        // and lets us clamp it to the working area so every day stays visible.
        var cal = new MonthCalendar
        {
            MaxSelectionCount = 1,
            SelectionStart = Value,
            ShowToday = true,
            ShowTodayCircle = true,
            BackColor = _p.Surface,
            ForeColor = _p.TextPrimary,
            TitleBackColor = _p.Sidebar,
            TitleForeColor = _p.TextPrimary,
            TrailingForeColor = _p.TextMuted
        };

        var pop = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ShowInTaskbar = false,
            BackColor = _p.Border,
            Padding = Padding.Empty,
            AutoScaleMode = AutoScaleMode.None
        };

        cal.DateSelected += (_, e) => { Value = e.Start; pop.Close(); };
        pop.Controls.Add(cal);
        cal.Location = new Point(1, 1);

        // PreferredSize reports a too-small value for MonthCalendar, which used
        // to clip the right-hand day columns. Force the native handle so the
        // control reveals its real system size, then size the popup to fit it
        // with a 1px themed border.
        _ = cal.Handle;
        var calSize = cal.Size;
        if (calSize.Width < 100 || calSize.Height < 100)
        {
            var preferred = cal.PreferredSize;
            calSize = preferred.Width >= 100 && preferred.Height >= 100
                ? preferred
                : new Size(240, 180);
        }
        pop.ClientSize = new Size(calSize.Width + 2, calSize.Height + 2);

        var screen = Screen.FromControl(this).WorkingArea;
        var below = PointToScreen(new Point(0, Height + 2));
        int x = Math.Max(screen.Left, Math.Min(below.X, screen.Right - pop.Width));
        int y = below.Y;
        if (y + pop.Height > screen.Bottom)
        {
            // Not enough room underneath: flip above the date field.
            y = PointToScreen(Point.Empty).Y - pop.Height - 2;
        }
        pop.Location = new Point(x, Math.Max(screen.Top, y));

        pop.Deactivate += (_, _) => pop.Close();
        var owner = FindForm();
        if (owner is not null) pop.Show(owner);
        else pop.Show();
        pop.BringToFront();
        cal.Focus();
    }
}

public class MultiBarChartControl : Control
{
    public record BarSeriesItem(string Label, decimal Val1, decimal Val2 = 0m);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public List<BarSeriesItem> Items { get; set; } = new();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Color1 { get; set; } = Theme.ElectricBlue;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? Color2 { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Legend1 { get; set; } = "Series 1";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Legend2 { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Unit { get; set; } = "₱";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color TextColor { get; set; } = Color.Gray;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color GridColor { get; set; } = Color.FromArgb(35, 148, 163, 184);

    public MultiBarChartControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Items.Count == 0 || Width < 120 || Height < 80) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        decimal max = Math.Max(1m, Items.Max(x => Math.Max(x.Val1, x.Val2)) * 1.15m);
        int padL = 64, padR = 16, padT = 24, padB = 28, w = Width - padL - padR, h = Height - padT - padB;
        using var gridPen = new Pen(GridColor) { DashStyle = DashStyle.Dot };
        using var txtBrush = new SolidBrush(TextColor);
        using var font = Theme.UiFont(8f);
        using var b1 = new SolidBrush(Color1);
        using var b2 = new SolidBrush(Color2 ?? Color1);

        g.FillRectangle(b1, Math.Max(10, Width - 230), 2, 9, 9);
        g.DrawString(Legend1, font, txtBrush, Math.Max(22, Width - 217), 0);
        if (Legend2 is not null && Color2.HasValue)
        {
            g.FillRectangle(b2, Math.Max(90, Width - 125), 2, 9, 9);
            g.DrawString(Legend2, font, txtBrush, Math.Max(102, Width - 112), 0);
        }

        for (int i = 0; i <= 4; i++)
        {
            int y = padT + h - (h * i / 4);
            g.DrawLine(gridPen, padL, y, padL + w, y);
            var val = max * i / 4m;
            var lbl = Unit == "₱" && val >= 1000m ? $"₱{val / 1000m:N0}k" : (Unit == "₱" ? $"₱{val:N0}" : $"{val:N0}");
            g.DrawString(lbl, font, txtBrush, 2, y - 7);
        }

        float slot = w / (float)Items.Count;
        bool dual = Color2.HasValue;
        for (int i = 0; i < Items.Count; i++)
        {
            float cx = padL + slot * i + slot * 0.2f, bw = dual ? Math.Min(36f, slot * 0.25f) : Math.Min(48f, slot * 0.42f);
            float h1 = (float)(Items[i].Val1 / max) * h;
            if (h1 > 2)
            {
                var r1 = new Rectangle((int)cx, (int)(padT + h - h1), (int)Math.Max(6, bw), (int)Math.Max(6, h1));
                using var p1 = RoundedPanel.CreateRoundedRect(r1, 5);
                using var lg1 = new LinearGradientBrush(r1, Color1, Color.FromArgb(70, Color1), 90f);
                g.FillPath(lg1, p1);
            }
            if (dual)
            {
                float h2 = (float)(Items[i].Val2 / max) * h;
                if (h2 > 2)
                {
                    var r2 = new Rectangle((int)(cx + bw + 5), (int)(padT + h - h2), (int)Math.Max(6, bw), (int)Math.Max(6, h2));
                    using var p2 = RoundedPanel.CreateRoundedRect(r2, 5);
                    using var lg2 = new LinearGradientBrush(r2, Color2!.Value, Color.FromArgb(70, Color2.Value), 90f);
                    g.FillPath(lg2, p2);
                }
            }
            g.DrawString(Items[i].Label, font, txtBrush, cx - 2, padT + h + 6);
        }
    }
}

public class SegmentedTabsControl : RoundedPanel
{
    private readonly List<(string Label, VectorIconKind Icon)> _tabs = new();
    private int _selectedIndex;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set { if (_selectedIndex != value && value >= 0 && value < _tabs.Count) { _selectedIndex = value; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); } }
    }

    public event EventHandler? SelectedIndexChanged;
    private readonly Palette _p;

    public SegmentedTabsControl(Palette p, params (string Label, VectorIconKind Icon)[] tabs)
    {
        _p = p;
        _tabs.AddRange(tabs);
        Radius = 11;
        BackColor = p.Input;
        BorderColor = p.Border;
        Size = new Size(Math.Max(220, tabs.Length * 165), 40);
        Cursor = Cursors.Hand;

        MouseClick += (_, e) =>
        {
            if (_tabs.Count == 0) return;
            int idx = Math.Clamp(e.X / (Width / _tabs.Count), 0, _tabs.Count - 1);
            SelectedIndex = idx;
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_tabs.Count == 0 || Width < 60) return;
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        int w = Width / _tabs.Count;
        for (int i = 0; i < _tabs.Count; i++)
        {
            var r = new Rectangle(i * w + 4, 4, w - 8, Height - 8);
            bool active = i == _selectedIndex;
            if (active)
            {
                using var path = CreateRoundedRect(r, 8);
                using var lgb = new LinearGradientBrush(r, Theme.ElectricBlue, Theme.BrandNavy, 45f);
                g.FillPath(lgb, path);
            }
            VectorIconPainter.Draw(g, _tabs[i].Icon, active ? Color.White : _p.TextSecondary, r.X + 12, r.Y + 8, 14);
            var tr = new Rectangle(r.X + 32, r.Y, r.Width - 36, r.Height);
            using var f = Theme.UiFont(9f, active);
            TextRenderer.DrawText(g, _tabs[i].Label, f, tr, active ? Color.White : _p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }
}



