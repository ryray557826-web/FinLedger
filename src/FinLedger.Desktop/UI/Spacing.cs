namespace FinLedger.Desktop.UI;

/// <summary>
/// 8px-grid spacing tokens shared by every screen, card, toolbar and modal.
/// The whole desktop rhythm is derived from these values so a layout built at
/// 1366x768 scales predictably to 1920x1080 without ad-hoc pixel tweaks.
/// </summary>
public static class Spacing
{
    /// <summary>Horizontal page gutter (4 x 8px).</summary>
    public const int PageLeftRight = 32;

    /// <summary>Vertical page gutter (3 x 8px).</summary>
    public const int PageTopBottom = 24;

    /// <summary>Inner padding for cards and content surfaces.</summary>
    public const int CardPadding = 22;

    /// <summary>Standard gap between sibling cards, rows and controls.</summary>
    public const int Gap = 12;

    /// <summary>Minimum interactive grid row height.</summary>
    public const int GridRow = 42;

    /// <summary>Height of a toolbar / action bar.</summary>
    public const int ActionBar = 52;

    /// <summary>Inset used by modal dialogs on all four sides.</summary>
    public const int ModalMargin = 28;

    /// <summary>Vertical rhythm between stacked form fields.</summary>
    public const int FieldSpacing = 12;

    /// <summary>Horizontal gap between right-aligned modal buttons.</summary>
    public const int ButtonGap = 10;
}
