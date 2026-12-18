using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FinLedger.Desktop.UI;

public class LogoControl : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IconOnly { get; set; }

    public LogoControl()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
        Size = new Size(260, 165);
    }

    private static string? FindLogoFile()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "assets", "brand", "finledger-logo.png");
        if (File.Exists(local)) return local;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 6 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "assets", "brand", "finledger-logo.png");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        var customPng = FindLogoFile();
        if (!IconOnly && customPng is not null)
        {
            using var img = Image.FromFile(customPng);
            float scale = Math.Min((float)Width / img.Width, (float)Height / img.Height);
            int w = (int)(img.Width * scale);
            int h = (int)(img.Height * scale);
            g.DrawImage(img, (Width - w) / 2, (Height - h) / 2, w, h);
            return;
        }

        using var bgBrush = new SolidBrush(Theme.BrandNavy);
        using var borderPen = new Pen(Theme.BrandLightBlue, IconOnly ? 1.5f : 2f);
        using var path = RoundedPanel.CreateRoundedRect(new Rectangle(1, 1, Width - 3, Height - 3), IconOnly ? 9 : 16);
        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        using var barBrush = new SolidBrush(Theme.BrandLightBlue);
        using var linePen = new Pen(Color.White, IconOnly ? 1.8f : 3f);

        if (IconOnly)
        {
            int bx = 6, baseLine = Height - 7;
            g.FillRectangle(barBrush, bx, baseLine - 8, 4, 8);
            g.FillRectangle(barBrush, bx + 6, baseLine - 13, 4, 13);
            g.FillRectangle(barBrush, bx + 12, baseLine - 10, 4, 10);
            g.FillRectangle(barBrush, bx + 18, baseLine - 17, 4, 17);
            g.DrawLine(linePen, 4, baseLine + 2, Width - 5, baseLine + 2);
            return;
        }

        int cx = Width / 2, baseY = 80;
        g.FillRectangle(barBrush, cx - 44, baseY - 22, 14, 22);
        g.FillRectangle(barBrush, cx - 22, baseY - 38, 14, 38);
        g.FillRectangle(barBrush, cx, baseY - 30, 14, 30);
        g.FillRectangle(barBrush, cx + 22, baseY - 50, 14, 50);
        g.DrawLine(linePen, cx - 54, baseY + 5, cx + 48, baseY + 5);

        using var titleFont = new Font("Segoe UI", 20f, FontStyle.Bold);
        using var tagFont = new Font("Segoe UI", 8.8f, FontStyle.Regular);
        using var sf = new StringFormat { Alignment = StringAlignment.Center };
        g.DrawString("FinLedger", titleFont, Brushes.White, cx, 94, sf);
        using var tagBrush = new SolidBrush(Theme.BrandLightBlue);
        g.DrawString("Accounting & Financial Management", tagFont, tagBrush, cx, 130, sf);
    }
}
