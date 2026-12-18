using FinLedger.Domain.Enums;
using FinLedger.Domain.Modules;

namespace FinLedger.Application.Services;

/// <summary>
/// Composes every built-in module plus licensed commercial add-ons. The desktop
/// shell builds its sidebar and validates navigation routes from this registry,
/// so adding a module never requires editing a hard-coded screen array.
/// </summary>
public sealed class ModuleRegistry
{
    private readonly List<IFinLedgerModule> _modules = new();

    public static ModuleRegistry Default { get; } = CreateDefault();

    public IReadOnlyList<IFinLedgerModule> Modules => _modules;

    public void Register(IFinLedgerModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (_modules.Any(m => string.Equals(m.ModuleId, module.ModuleId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Module '{module.ModuleId}' is already registered.");
        _modules.Add(module);
    }

    public bool IsModuleEnabled(string moduleId) =>
        _modules.FirstOrDefault(m => string.Equals(m.ModuleId, moduleId, StringComparison.OrdinalIgnoreCase))
            ?.IsEnabled == true;

    public IFinLedgerModule? Find(string moduleId) =>
        _modules.FirstOrDefault(m => string.Equals(m.ModuleId, moduleId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Role-filtered, deterministically ordered navigation. Items are also
    /// validated against <see cref="ScreenAccessPolicy"/> so the registry and
    /// the render-time guard can never drift apart.
    /// </summary>
    public IEnumerable<ModuleMenuItem> GetNavigationForRole(UserRole role) =>
        _modules
            .Where(m => m.IsEnabled && m.IsLicensed && m.AllowedRoles.Contains(role))
            .SelectMany(m => m.MenuItems)
            .Where(i => i.Roles.Contains(role))
            .Where(i => string.Equals(i.Route, "Dashboard", StringComparison.OrdinalIgnoreCase)
                        || ScreenAccessPolicy.CanAccess(role, i.Route))
            .GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(i => i.Order)
            .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static ModuleRegistry CreateDefault()
    {
        var registry = new ModuleRegistry();
        registry.Register(new WorkspaceModule());
        registry.Register(new SecurityAdminModule());
        registry.Register(new GeneralLedgerModule());
        registry.Register(new ReceivablesPayablesModule());
        registry.Register(new ExpensesBudgetsModule());
        registry.Register(new InsightsReportingModule());
        registry.Register(new CloudOperationsModule());
        registry.Register(new SalesCrmModule());
        return registry;
    }
}

/// <summary>
/// Shared module metadata implementation. Concrete modules only declare their
/// identity, licence scope and menu contributions.
/// </summary>
public abstract class FinLedgerModuleBase : IFinLedgerModule
{
    protected FinLedgerModuleBase(
        string moduleId,
        string displayName,
        string description,
        IReadOnlyCollection<UserRole> allowedRoles,
        IReadOnlyList<ModuleMenuItem> menuItems)
    {
        ModuleId = moduleId;
        DisplayName = displayName;
        Description = description;
        Version = "1.0.0";
        AllowedRoles = allowedRoles;
        MenuItems = menuItems;
    }

    public string ModuleId { get; }
    public string DisplayName { get; }
    public string Description { get; }
    public string Version { get; }
    public bool IsLicensed { get; init; } = true;
    public bool IsEnabled { get; init; } = true;
    public IReadOnlyCollection<UserRole> AllowedRoles { get; }
    public IReadOnlyList<ModuleMenuItem> MenuItems { get; }

    protected static UserRole[] AllRoles => Enum.GetValues<UserRole>();

    protected static UserRole[] Roles(params UserRole[] roles) => roles;

    protected static IReadOnlyList<ModuleMenuItem> Items(
        params (string Id, string Title, VectorIconKind Icon, string Route, int Order, UserRole[] Roles)[] items) =>
        items.Select(i => new ModuleMenuItem(i.Id, i.Title, i.Icon, i.Route, i.Order, i.Roles)).ToList();
}

public sealed class WorkspaceModule : FinLedgerModuleBase
{
    public WorkspaceModule() : base(
        "MOD_WORKSPACE", "Workspace", "Role-specific dashboard landing pages.",
        AllRoles, Items(
            ("DASHBOARD", "Dashboard", VectorIconKind.Dashboard, "Dashboard", 0, AllRoles)))
    { }
}

public sealed class SecurityAdminModule : FinLedgerModuleBase
{
    public SecurityAdminModule() : base(
        "MOD_SECURITY", "Security & Administration",
        "Users, departments, fiscal control, audit trail and backups.",
        AllRoles, Items(
            ("SEC_USERS", "Users & Roles", VectorIconKind.Users, "Users & Roles", 10, Roles(UserRole.SuperAdmin)),
            ("SEC_DEPT", "Departments", VectorIconKind.Building, "Departments", 11, Roles(UserRole.SuperAdmin)),
            ("SEC_PERIOD", "Fiscal Periods", VectorIconKind.Calendar, "Fiscal Periods", 12, Roles(UserRole.SuperAdmin)),
            ("SEC_AUDIT", "Audit Trail", VectorIconKind.Shield, "Audit Trail", 13, Roles(UserRole.SuperAdmin, UserRole.Auditor)),
            ("SEC_ALERT_RULES", "Alert Rules & Thresholds", VectorIconKind.Bell, "Alert Rules & Thresholds", 14, Roles(UserRole.SuperAdmin)),
            ("SEC_MODULES", "Module Manager", VectorIconKind.Sliders, "Module Manager", 15, Roles(UserRole.SuperAdmin)),
            ("SEC_BACKUP", "Database Backup & Restore", VectorIconKind.Shield, "Database Backup & Restore", 16, Roles(UserRole.SuperAdmin))))
    { }
}

public sealed class GeneralLedgerModule : FinLedgerModuleBase
{
    public GeneralLedgerModule() : base(
        "MOD_GL", "General Ledger",
        "Chart of accounts, tax codes and the double-entry journal.",
        AllRoles, Items(
            ("GL_COA", "Chart of Accounts", VectorIconKind.Book, "Chart of Accounts", 20, Roles(UserRole.Accountant)),
            ("GL_TAX", "Tax Codes", VectorIconKind.Percent, "Tax Codes", 21, Roles(UserRole.Accountant)),
            ("GL_JOURNAL", "Journal Entries", VectorIconKind.Book, "Journal Entries", 22, Roles(UserRole.Accountant, UserRole.Auditor))))
    { }
}

public sealed class ReceivablesPayablesModule : FinLedgerModuleBase
{
    public ReceivablesPayablesModule() : base(
        "MOD_AR_AP", "Receivables & Payables",
        "Customers, vendors, invoices, bills, disbursements and aging.",
        AllRoles, Items(
            ("AR_CUSTOMERS", "Customers", VectorIconKind.Users, "Customers", 30, Roles(UserRole.Accountant)),
            ("AP_VENDORS", "Vendors", VectorIconKind.Users, "Vendors", 31, Roles(UserRole.Accountant)),
            ("AR_INVOICES", "Invoices (AR)", VectorIconKind.Receipt, "Invoices (AR)", 32, Roles(UserRole.Accountant, UserRole.Auditor)),
            ("AP_BILLS", "Vendor Bills (AP)", VectorIconKind.Receipt, "Vendor Bills (AP)", 33, Roles(UserRole.Accountant, UserRole.Auditor)),
            ("AR_DISBURSEMENTS", "Disbursements", VectorIconKind.Coins, "Disbursements", 34, Roles(UserRole.Accountant)),
            ("AR_AP_AGING", "AR/AP Aging", VectorIconKind.Target, "AR/AP Aging", 35, Roles(UserRole.Accountant, UserRole.Auditor))))
    { }
}

public sealed class ExpensesBudgetsModule : FinLedgerModuleBase
{
    public ExpensesBudgetsModule() : base(
        "MOD_EXPENSES", "Expenses & Budgets",
        "Claims, approvals, budgets, variance analysis and projections.",
        AllRoles, Items(
            ("EXP_APPROVALS", "Approval Queue", VectorIconKind.Check, "Approval Queue", 40, Roles(UserRole.FinanceManager)),
            ("EXP_BUDGETS", "Budgets & Limits", VectorIconKind.Target, "Budgets & Limits", 41, Roles(UserRole.FinanceManager)),
            ("EXP_BVA", "Budget vs Actual", VectorIconKind.Target, "Budget vs Actual", 42, Roles(UserRole.FinanceManager)),
            ("EXP_QOQ", "QoQ Comparison", VectorIconKind.Chart, "QoQ Comparison", 43, Roles(UserRole.FinanceManager)),
            ("EXP_PROJECTIONS", "Projections", VectorIconKind.TrendUp, "Projections", 44, Roles(UserRole.FinanceManager)),
            ("EXP_SMART_ALERTS", "Smart Alerts", VectorIconKind.Bell, "Smart Alerts", 45, Roles(UserRole.FinanceManager)),
            ("EXP_VENDOR_DIR", "Vendor Directory", VectorIconKind.Users, "Vendor Directory", 46, Roles(UserRole.OfficeClerk)),
            ("EXP_NEW_CLAIM", "New Expense Claim", VectorIconKind.Receipt, "New Expense Claim", 47, Roles(UserRole.OfficeClerk)),
            ("EXP_MY_CLAIMS", "My Claims", VectorIconKind.Receipt, "My Claims", 48, Roles(UserRole.OfficeClerk)),
            ("EXP_MY_NOTIFICATIONS", "My Notifications", VectorIconKind.Bell, "My Notifications", 49, Roles(UserRole.OfficeClerk))))
    { }
}

public sealed class InsightsReportingModule : FinLedgerModuleBase
{
    public InsightsReportingModule() : base(
        "MOD_INSIGHTS", "Insights & Reporting",
        "PFRS financial statements, tax summaries and role notifications.",
        AllRoles, Items(
            ("RPT_FS", "Financial Statements", VectorIconKind.Chart, "Financial Statements", 50, Roles(UserRole.Accountant, UserRole.FinanceManager, UserRole.Auditor)),
            ("RPT_TAX", "Tax Summary", VectorIconKind.Percent, "Tax Summary", 51, Roles(UserRole.Accountant, UserRole.FinanceManager, UserRole.Auditor)),
            ("RPT_NOTIFS", "Notifications Overview", VectorIconKind.Bell, "Notifications Overview", 52, Roles(UserRole.SuperAdmin, UserRole.Accountant, UserRole.Auditor))))
    { }
}

public sealed class CloudOperationsModule : FinLedgerModuleBase
{
    public CloudOperationsModule() : base(
        "MOD_CLOUD", "Cloud Operations",
        "Local SQL Server to MonsterASP cloud synchronisation console.",
        AllRoles, Items(
            ("CLOUD_SYNC", "Cloud Sync & Comparison", VectorIconKind.Refresh, "Cloud Sync & Comparison", 60, Roles(UserRole.SuperAdmin, UserRole.Accountant, UserRole.FinanceManager))))
    { }
}

public sealed class SalesCrmModule : FinLedgerModuleBase
{
    private static readonly UserRole[] CrmRoles =
        { UserRole.Accountant, UserRole.FinanceManager };

    public SalesCrmModule() : base(
        "MOD_CRM", "Sales & CRM",
        "Sales pipeline, quotations and one-click quote-to-invoice conversion.",
        CrmRoles, Items(
            ("CRM_PIPELINE", "Sales & CRM", VectorIconKind.Users, "Sales & CRM", 70, CrmRoles)))
    { }
}
