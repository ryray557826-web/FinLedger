using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace FinLedger.Desktop.UI;

/// <summary>
/// In-app receipt viewer for the Office Clerk workspace. Raster receipts are
/// rendered in a zoomable picture box; PDF receipts are hosted in the embedded
/// browser with an explicit fallback to the system PDF reader.
/// </summary>
public static class ReceiptViewer
{
    public static void Show(Palette p, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            UiFactory.Error("The selected receipt file could not be found.");
            return;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        var (dlg, body) = UiFactory.CreateModal("Receipt Preview", 820, 660, p, VectorIconKind.Receipt);

        var caption = UiFactory.Label(Path.GetFileName(path), p, 9.5f, true, p.TextPrimary);
        caption.Dock = DockStyle.Top;
        caption.Height = 26;
        caption.AutoSize = false;
        caption.TextAlign = ContentAlignment.MiddleLeft;

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };
        var btnClose = UiFactory.OutlineButton("Close", p, 96, 36);
        btnClose.Click += (_, _) => dlg.Close();
        var btnOpen = UiFactory.OutlineButton("Open in System Viewer", p, 180, 36);
        btnOpen.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                UiFactory.Error($"Unable to open the receipt: {ex.Message}");
            }
        };
        footer.Controls.AddRange(new Control[] { btnClose, btnOpen });

        Control content;
        if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif")
        {
            var picture = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = p.IsDark ? Color.FromArgb(8, 12, 20) : Color.FromArgb(240, 244, 250),
                BorderStyle = BorderStyle.None
            };
            try { picture.Image = Image.FromFile(path); }
            catch (Exception ex)
            {
                var fallback = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = $"Receipt image could not be previewed.\r\n{ex.Message}",
                    ForeColor = p.TextSecondary,
                    BackColor = Color.Transparent,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = Theme.UiFont(9.5f)
                };
                picture.Dispose();
                content = fallback;
                goto BodyAssembly;
            }
            dlg.FormClosed += (_, _) => picture.Image?.Dispose();
            content = picture;
        }
        else if (ext == ".pdf")
        {
            var browser = new WebBrowser
            {
                Dock = DockStyle.Fill,
                ScriptErrorsSuppressed = true,
                AllowNavigation = true,
                IsWebBrowserContextMenuEnabled = false
            };
            try { browser.Navigate(new Uri(path)); }
            catch { /* fall back to the external viewer button */ }
            content = browser;
        }
        else
        {
            content = new Label
            {
                Dock = DockStyle.Fill,
                Text = $"Preview is not available for '{ext}' receipts.\r\nUse Open in System Viewer.",
                ForeColor = p.TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = Theme.UiFont(9.5f)
            };
        }

    BodyAssembly:
        body.Controls.Add(content);
        body.Controls.Add(footer);
        body.Controls.Add(caption);
        dlg.ShowDialog();
    }
}
