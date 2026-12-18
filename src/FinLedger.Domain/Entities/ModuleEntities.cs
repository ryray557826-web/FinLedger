using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

/// <summary>
/// Persisted module catalog entry. Built-in modules are seeded from
/// <c>ModuleRegistry</c> on first run; custom modules are created by a
/// SuperAdmin from the Module Manager screen and never require a rebuild or a
/// database schema change. The row keeps licensing, enablement, ordering and
/// role access so the product can grow without editing the navigation shell.
/// </summary>
public class SystemModule
{
    public int ModuleID { get; set; }

    /// <summary>Stable identifier such as <c>MOD_GL</c> or <c>CUSTOM_INVENTORY</c>.</summary>
    public string ModuleCode { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Name of a <see cref="VectorIconKind"/> value; invalid values fall back safely.</summary>
    public string Icon { get; set; } = nameof(VectorIconKind.Sliders);

    public string Version { get; set; } = "1.0.0";

    /// <summary>False when the commercial licence/add-on is not activated.</summary>
    public bool IsLicensed { get; set; } = true;

    /// <summary>False hides the whole module from navigation without deleting history.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Built-in modules ship with the application and cannot be deleted.</summary>
    public bool IsBuiltIn { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Comma-separated <see cref="UserRole"/> names, e.g. <c>SuperAdmin,Auditor</c>.</summary>
    public string AllowedRoles { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Username of the last SuperAdmin who changed the module definition.</summary>
    public string? UpdatedBy { get; set; }

    public ICollection<ModuleFeature> Features { get; set; } = new List<ModuleFeature>();
}

/// <summary>
/// A capability, report, policy or quick link inside a module. Custom modules
/// expose their features on a generated workspace screen, which lets the
/// SuperAdmin assemble useful screens without shipping new code.
/// </summary>
public class ModuleFeature
{
    public int FeatureID { get; set; }

    public int ModuleID { get; set; }

    public SystemModule Module { get; set; } = null!;

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Optional internal screen route (for example <c>Financial Statements</c>).</summary>
    public string? Route { get; set; }

    /// <summary>Optional http(s) link, for example documentation or a third-party tool.</summary>
    public string? ExternalUrl { get; set; }

    /// <summary>Optional accountable person or team shown on the feature card.</summary>
    public string? Owner { get; set; }

    public int SortOrder { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>Seeded menu items are owned by the build and cannot be removed in the UI.</summary>
    public bool IsBuiltIn { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
