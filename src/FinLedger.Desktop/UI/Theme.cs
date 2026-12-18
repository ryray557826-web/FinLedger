using System.Drawing;
using System.Windows.Forms;
using FinLedger.Domain.Enums;

namespace FinLedger.Desktop.UI;

public static class Theme
{
    public static readonly Color BrandNavy = ColorTranslator.FromHtml("#1F3864");
    public static readonly Color BrandNavyDeep = ColorTranslator.FromHtml("#0D1526");
    public static readonly Color BrandLightBlue = ColorTranslator.FromHtml("#9DC3E6");
    public static readonly Color ElectricBlue = ColorTranslator.FromHtml("#2563EB");
    public static readonly Color ElectricViolet = ColorTranslator.FromHtml("#7C3AED");

    public static readonly Color StatusSuccess = ColorTranslator.FromHtml("#16A34A");
    public static readonly Color StatusWarning = ColorTranslator.FromHtml("#D97706");
    public static readonly Color StatusDanger = ColorTranslator.FromHtml("#DC2626");

    /// <summary>
    /// Base readability scale for the whole desktop UI. 1.15 is the slightly
    /// enlarged default; users can fine-tune 100%-150% from My Profile.
    /// </summary>
    public static float FontScale { get; set; } = 1.15f;

    /// <summary>
    /// Creates a UI font. The old implementation stopped at 7.5pt which made
    /// dense labels hard to read on high-DPI displays; the floor is now 8.5pt so
    /// every caption keeps a comfortable minimum size.
    /// </summary>
    public static Font UiFont(float baseSize, bool bold = false) =>
        new("Segoe UI", Math.Max(8.5f, baseSize * FontScale), bold ? FontStyle.Bold : FontStyle.Regular);

    /// <summary>Formats the numeric database key as a human-friendly employee ID.</summary>
    public static string FormatEmployeeId(int userId) => $"EMP-{userId:D4}";

    /// <summary>
    /// Re-scales fonts on every open form when the user changes the text-size
    /// preference. Newly constructed screens already use <see cref="UiFont"/>,
    /// so this keeps the live shell (header, sidebar, cards and grids) in sync.
    /// </summary>
    public static void ApplyFontScale(float previousScale, float currentScale)
    {
        if (previousScale <= 0f || currentScale <= 0f) return;
        float ratio = currentScale / previousScale;
        if (Math.Abs(ratio - 1f) < 0.001f) return;

        foreach (Form form in System.Windows.Forms.Application.OpenForms)
            ScaleControlTree(form, ratio);
    }

    private static void ScaleControlTree(Control control, float ratio)
    {
        try
        {
            if (control.Font is not null)
                control.Font = ScaleFont(control.Font, ratio);
        }
        catch
        {
            // Font construction can fail only for malformed sizes; keep the UI alive.
        }

        if (control is DataGridView grid)
            ScaleGrid(grid, ratio);

        foreach (Control child in control.Controls)
            ScaleControlTree(child, ratio);
    }

    private static void ScaleGrid(DataGridView grid, float ratio)
    {
        var headerFont = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
        var cellFont = grid.DefaultCellStyle.Font ?? grid.Font;
        if (headerFont is not null) grid.ColumnHeadersDefaultCellStyle.Font = ScaleFont(headerFont, ratio);
        if (cellFont is not null) grid.DefaultCellStyle.Font = ScaleFont(cellFont, ratio);

        grid.ColumnHeadersHeight = (int)Math.Round(grid.ColumnHeadersHeight * ratio);
        grid.RowTemplate.Height = (int)Math.Round(grid.RowTemplate.Height * ratio);
        foreach (DataGridViewRow row in grid.Rows)
            row.Height = (int)Math.Round(row.Height * ratio);
    }

    private static Font ScaleFont(Font font, float ratio) =>
        new(font.FontFamily, Math.Max(7.5f, font.SizeInPoints * ratio), font.Style, GraphicsUnit.Point);

    public static Color GetRoleAccent(UserRole role) => role switch
    {
        UserRole.SuperAdmin => ColorTranslator.FromHtml("#7C3AED"),
        UserRole.Accountant => ColorTranslator.FromHtml("#2563EB"),
        UserRole.FinanceManager => ColorTranslator.FromHtml("#D97706"),
        UserRole.OfficeClerk => ColorTranslator.FromHtml("#0D9488"),
        UserRole.Auditor => ColorTranslator.FromHtml("#059669"),
        _ => ElectricBlue
    };

    public static string GetRoleDisplayName(UserRole role) => role switch
    {
        UserRole.SuperAdmin => "System Administrator",
        UserRole.Accountant => "Accountant / Bookkeeper",
        UserRole.FinanceManager => "Finance Manager / Approver",
        UserRole.OfficeClerk => "Office Clerk",
        UserRole.Auditor => "Auditor (Read-Only)",
        _ => role.ToString()
    };

    public static string GetWorkspaceName(UserRole role) => role switch
    {
        UserRole.SuperAdmin => "Administration Console",
        UserRole.Accountant => "Accountant Workbench",
        UserRole.FinanceManager => "Executive Cockpit",
        UserRole.OfficeClerk => "My Workspace",
        UserRole.Auditor => "Audit & Compliance View",
        _ => "FinLedger"
    };

    public static Palette GetPalette(bool isDark) => isDark
        ? new Palette(
            Canvas: ColorTranslator.FromHtml("#070A11"),
            Surface: ColorTranslator.FromHtml("#101522"),
            Elevated: ColorTranslator.FromHtml("#161D2E"),
            Sidebar: ColorTranslator.FromHtml("#0C101B"),
            SidebarText: ColorTranslator.FromHtml("#94A3B8"),
            Input: ColorTranslator.FromHtml("#0B0F19"),
            Border: ColorTranslator.FromHtml("#212B42"),
            TextPrimary: ColorTranslator.FromHtml("#F8FAFC"),
            TextSecondary: ColorTranslator.FromHtml("#94A3B8"),
            TextMuted: ColorTranslator.FromHtml("#64748B"),
            IsDark: true)
        : new Palette(
            Canvas: ColorTranslator.FromHtml("#EAEFF6"),
            Surface: ColorTranslator.FromHtml("#FAFBFD"),
            Elevated: ColorTranslator.FromHtml("#E1E8F2"),
            Sidebar: ColorTranslator.FromHtml("#182B4D"),
            SidebarText: ColorTranslator.FromHtml("#CBD5E1"),
            Input: ColorTranslator.FromHtml("#FFFFFF"),
            Border: ColorTranslator.FromHtml("#CBD5E1"),
            TextPrimary: ColorTranslator.FromHtml("#1E293B"),
            TextSecondary: ColorTranslator.FromHtml("#334155"),
            TextMuted: ColorTranslator.FromHtml("#475569"),
            IsDark: false);
}

public record Palette(
    Color Canvas, Color Surface, Color Elevated, Color Sidebar, Color SidebarText, Color Input,
    Color Border, Color TextPrimary, Color TextSecondary, Color TextMuted, bool IsDark);

