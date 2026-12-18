using FinLedger.Domain.Enums;

namespace FinLedger.Application.Services;

/// <summary>
/// Single source of truth for which workspace screens a role may open. The
/// desktop shell uses this for both sidebar construction and the RenderScreen
/// guard, and the test suite verifies the full role/screen matrix.
/// </summary>
public static class ScreenAccessPolicy
{
    private static readonly IReadOnlyDictionary<UserRole, HashSet<string>> Allowed =
        new Dictionary<UserRole, HashSet<string>>
        {
            [UserRole.SuperAdmin] = new(StringComparer.OrdinalIgnoreCase)
            {
                "Users & Roles", "Departments", "Fiscal Periods", "Audit Trail",
                "Alert Rules & Thresholds", "Module Manager", "Database Backup & Restore", "Cloud Sync & Comparison",
                "Notifications Overview"
            },
            [UserRole.Accountant] = new(StringComparer.OrdinalIgnoreCase)
            {
                "Chart of Accounts", "Tax Codes", "Journal Entries", "Customers", "Vendors",
                "Invoices (AR)", "Vendor Bills (AP)", "Disbursements", "AR/AP Aging",
                "Financial Statements", "Tax Summary", "Cloud Sync & Comparison",
                "Notifications Overview", "Sales & CRM"
            },
            [UserRole.FinanceManager] = new(StringComparer.OrdinalIgnoreCase)
            {
                "Approval Queue", "Budgets & Limits", "Budget vs Actual", "QoQ Comparison",
                "Projections", "Smart Alerts", "Financial Statements", "Tax Summary",
                "Cloud Sync & Comparison", "Sales & CRM"
            },
            [UserRole.OfficeClerk] = new(StringComparer.OrdinalIgnoreCase)
            {
                "New Expense Claim", "My Claims", "My Notifications", "Vendor Directory"
            },
            [UserRole.Auditor] = new(StringComparer.OrdinalIgnoreCase)
            {
                "Audit Trail", "AR/AP Aging", "Financial Statements", "Tax Summary",
                "Notifications Overview", "Journal Entries", "Invoices (AR)", "Vendor Bills (AP)"
            }
        };

    /// <summary>Every role may open its own dashboard.</summary>
    public static bool CanAccess(UserRole role, string screenName)
    {
        if (string.IsNullOrWhiteSpace(screenName)) return false;
        if (string.Equals(screenName, "Dashboard", StringComparison.OrdinalIgnoreCase)) return true;
        return Allowed.TryGetValue(role, out var screens) && screens.Contains(screenName);
    }

    public static IReadOnlyCollection<string> ScreensFor(UserRole role) =>
        Allowed.TryGetValue(role, out var screens) ? screens : Array.Empty<string>();
}
