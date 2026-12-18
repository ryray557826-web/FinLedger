using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Modules;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public sealed record ModuleFeatureInfo(
    int FeatureID,
    string Title,
    string Description,
    string? Route,
    string? ExternalUrl,
    string? Owner,
    int SortOrder,
    bool IsEnabled,
    bool IsBuiltIn);

public sealed record ModuleInfo(
    int ModuleID,
    string ModuleCode,
    string DisplayName,
    string Description,
    string Icon,
    string Version,
    bool IsLicensed,
    bool IsEnabled,
    bool IsBuiltIn,
    int SortOrder,
    IReadOnlyList<UserRole> AllowedRoles,
    IReadOnlyList<ModuleFeatureInfo> Features,
    DateTime UpdatedAt,
    string? UpdatedBy);

public sealed record NavigationEntry(
    string ModuleCode,
    string ModuleName,
    string Title,
    string Route,
    VectorIconKind Icon,
    int Order,
    bool IsCustom);

/// <summary>
/// Database-backed module catalog. Built-in module metadata is synchronised
/// from <see cref="ModuleRegistry"/> so the application keeps a single source of
/// truth, while custom modules and features are stored in
/// <c>SYSTEM_MODULES</c> / <c>MODULE_FEATURES</c> and can be created by a
/// SuperAdmin at runtime.
/// </summary>
public static class ModuleCatalogService
{
    public static readonly UserRole[] ModuleAdminRoles = { UserRole.SuperAdmin };

    private static readonly string[] ReservedScreenNames = ModuleRegistry.Default.Modules
        .SelectMany(m => m.MenuItems)
        .Select(i => i.Title)
        .Append("Dashboard")
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    // ---------------------------------------------------------------------
    // Seeding and reading
    // ---------------------------------------------------------------------

    /// <summary>
    /// Creates one row per built-in module and one feature per menu item. Safe
    /// to call on every startup: existing rows and user edits are preserved.
    /// </summary>
    public static async Task SeedBuiltInModulesAsync(
        IFinLedgerDbContext db,
        CancellationToken ct = default)
    {
        var existing = await db.SystemModules
            .Include(m => m.Features)
            .ToListAsync(ct);

        foreach (var definition in ModuleRegistry.Default.Modules)
        {
            var row = existing.FirstOrDefault(m =>
                string.Equals(m.ModuleCode, definition.ModuleId, StringComparison.OrdinalIgnoreCase));

            if (row is null)
            {
                row = new SystemModule
                {
                    ModuleCode = definition.ModuleId,
                    DisplayName = definition.DisplayName,
                    Description = definition.Description,
                    Icon = (definition.MenuItems.FirstOrDefault()?.Icon ?? VectorIconKind.Sliders).ToString(),
                    Version = definition.Version,
                    IsLicensed = definition.IsLicensed,
                    IsEnabled = definition.IsEnabled,
                    IsBuiltIn = true,
                    SortOrder = definition.MenuItems.Count == 0 ? 0 : definition.MenuItems.Min(i => i.Order),
                    AllowedRoles = JoinRoles(definition.AllowedRoles),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = "system"
                };
                db.SystemModules.Add(row);
                existing.Add(row);
            }

            foreach (var item in definition.MenuItems)
            {
                var feature = row.Features.FirstOrDefault(f =>
                    f.IsBuiltIn &&
                    string.Equals(f.Route, item.Route, StringComparison.OrdinalIgnoreCase));

                if (feature is null)
                {
                    row.Features.Add(new ModuleFeature
                    {
                        Title = item.Title,
                        Description = $"Built-in {definition.DisplayName} screen.",
                        Route = item.Route,
                        SortOrder = item.Order,
                        IsEnabled = true,
                        IsBuiltIn = true,
                        CreatedAt = DateTime.UtcNow
                    });
                }
                else
                {
                    // Keep captions/order aligned with the compiled menu without
                    // touching the operator-controlled enabled flag.
                    feature.Title = item.Title;
                    feature.SortOrder = item.Order;
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }

    public static async Task<List<ModuleInfo>> GetModulesAsync(
        IFinLedgerDbContext db,
        CancellationToken ct = default)
    {
        var rows = await db.SystemModules
            .AsNoTracking()
            .Include(m => m.Features)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.DisplayName)
            .ToListAsync(ct);

        return rows.Select(ToInfo).ToList();
    }

    public static async Task<ModuleInfo?> GetModuleAsync(
        IFinLedgerDbContext db,
        int moduleId,
        CancellationToken ct = default)
    {
        var row = await db.SystemModules
            .AsNoTracking()
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.ModuleID == moduleId, ct);
        return row is null ? null : ToInfo(row);
    }

    public static async Task<ModuleInfo?> GetModuleByDisplayNameAsync(
        IFinLedgerDbContext db,
        string displayName,
        CancellationToken ct = default)
    {
        var name = (displayName ?? string.Empty).Trim();
        var row = await db.SystemModules
            .AsNoTracking()
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.DisplayName.ToLower() == name.ToLower(), ct);
        return row is null ? null : ToInfo(row);
    }

    // ---------------------------------------------------------------------
    // Navigation
    // ---------------------------------------------------------------------

    /// <summary>
    /// Role-filtered navigation. Built-in modules are resolved from the compiled
    /// registry but respect the catalog's enabled/licensed/role switches and
    /// disabled menu items. Custom modules contribute a single workspace route.
    /// </summary>
    public static List<NavigationEntry> GetNavigation(IFinLedgerDbContext db, UserRole role)
    {
        var modules = db.SystemModules
            .AsNoTracking()
            .Include(m => m.Features)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.DisplayName)
            .ToList();

        var registryCodes = new HashSet<string>(
            ModuleRegistry.Default.Modules.Select(m => m.ModuleId),
            StringComparer.OrdinalIgnoreCase);

        var entries = new List<NavigationEntry>();

        foreach (var definition in ModuleRegistry.Default.Modules)
        {
            var row = modules.FirstOrDefault(m =>
                string.Equals(m.ModuleCode, definition.ModuleId, StringComparison.OrdinalIgnoreCase));

            bool enabled = row?.IsEnabled ?? definition.IsEnabled;
            bool licensed = row?.IsLicensed ?? definition.IsLicensed;
            var allowedRoles = row is null
                ? definition.AllowedRoles
                : ParseRoles(row.AllowedRoles);

            if (!enabled || !licensed || !allowedRoles.Contains(role)) continue;

            foreach (var item in definition.MenuItems)
            {
                if (!item.Roles.Contains(role)) continue;

                bool isDashboard = string.Equals(item.Route, "Dashboard", StringComparison.OrdinalIgnoreCase);
                if (!isDashboard && !ScreenAccessPolicy.CanAccess(role, item.Route)) continue;

                var feature = row?.Features.FirstOrDefault(f =>
                    f.IsBuiltIn &&
                    string.Equals(f.Route, item.Route, StringComparison.OrdinalIgnoreCase));
                if (feature is { IsEnabled: false }) continue;

                entries.Add(new NavigationEntry(
                    definition.ModuleId,
                    definition.DisplayName,
                    item.Title,
                    item.Route,
                    item.Icon,
                    item.Order,
                    IsCustom: false));
            }
        }

        foreach (var row in modules.Where(m =>
                     !m.IsBuiltIn &&
                     !registryCodes.Contains(m.ModuleCode) &&
                     m.IsEnabled &&
                     m.IsLicensed &&
                     ParseRoles(m.AllowedRoles).Contains(role)))
        {
            entries.Add(new NavigationEntry(
                row.ModuleCode,
                row.DisplayName,
                row.DisplayName,
                row.DisplayName,
                ParseIcon(row.Icon),
                row.SortOrder,
                IsCustom: true));
        }

        // The dashboard is always available, even if a legacy database has no
        // workspace row yet.
        if (!entries.Any(e => string.Equals(e.Route, "Dashboard", StringComparison.OrdinalIgnoreCase)))
        {
            entries.Add(new NavigationEntry(
                "MOD_WORKSPACE", "Workspace", "Dashboard", "Dashboard",
                VectorIconKind.Dashboard, 0, IsCustom: false));
        }

        return entries
            .GroupBy(e => e.Route, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(e => e.Order)
            .ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static HashSet<string> GetAllowedRoutes(IFinLedgerDbContext db, UserRole role) =>
        new(GetNavigation(db, role).Select(n => n.Route), StringComparer.OrdinalIgnoreCase)
        {
            "Dashboard"
        };

    /// <summary>
    /// Render-time guard used by the shell. It understands both the static
    /// role matrix and custom module routes.
    /// </summary>
    public static bool CanAccess(IFinLedgerDbContext db, UserRole role, string route)
    {
        if (string.IsNullOrWhiteSpace(route)) return false;
        if (string.Equals(route, "Dashboard", StringComparison.OrdinalIgnoreCase)) return true;

        var custom = db.SystemModules
            .AsNoTracking()
            .FirstOrDefault(m =>
                !m.IsBuiltIn &&
                m.DisplayName.ToLower() == route.ToLower());

        if (custom is not null)
        {
            return custom.IsEnabled
                   && custom.IsLicensed
                   && ParseRoles(custom.AllowedRoles).Contains(role);
        }

        var owningModule = ModuleRegistry.Default.Modules.FirstOrDefault(m =>
            m.MenuItems.Any(i => string.Equals(i.Route, route, StringComparison.OrdinalIgnoreCase)));

        if (owningModule is not null)
        {
            var row = db.SystemModules
                .AsNoTracking()
                .Include(m => m.Features)
                .FirstOrDefault(m => m.ModuleCode == owningModule.ModuleId);

            if (row is not null)
            {
                if (!row.IsEnabled || !row.IsLicensed) return false;
                if (!ParseRoles(row.AllowedRoles).Contains(role)) return false;

                var feature = row.Features.FirstOrDefault(f =>
                    f.IsBuiltIn &&
                    string.Equals(f.Route, route, StringComparison.OrdinalIgnoreCase));
                if (feature is { IsEnabled: false }) return false;
            }
        }

        return ScreenAccessPolicy.CanAccess(role, route);
    }

    // ---------------------------------------------------------------------
    // Module administration
    // ---------------------------------------------------------------------

    public static async Task<int> CreateCustomModuleAsync(
        IFinLedgerDbContext db,
        int actorUserId,
        string displayName,
        string description,
        string icon,
        string version,
        IReadOnlyCollection<UserRole> roles,
        bool isLicensed,
        bool isEnabled,
        int sortOrder)
    {
        var actor = await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "SYSTEM_MODULES", "create a module", ModuleAdminRoles);

        displayName = (displayName ?? string.Empty).Trim();
        if (displayName.Length < 3)
            throw new InvalidOperationException("Module name must be at least 3 characters.");
        if (roles.Count == 0)
            throw new InvalidOperationException("Select at least one role that can open this module.");

        await EnsureDisplayNameAvailableAsync(db, displayName);
        var code = await BuildUniqueCodeAsync(db, displayName);

        var module = new SystemModule
        {
            ModuleCode = code,
            DisplayName = displayName,
            Description = (description ?? string.Empty).Trim(),
            Icon = NormalizeIcon(icon),
            Version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim(),
            IsLicensed = isLicensed,
            IsEnabled = isEnabled,
            IsBuiltIn = false,
            SortOrder = sortOrder > 0 ? sortOrder : await NextSortOrderAsync(db),
            AllowedRoles = JoinRoles(roles),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            UpdatedBy = actor.UserName
        };

        db.SystemModules.Add(module);
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "SYSTEM_MODULES", module.ModuleID, AuditActionType.Insert,
            oldValues: null, newValues: ModuleSnapshot(module));

        return module.ModuleID;
    }

    public static async Task UpdateModuleAsync(
        IFinLedgerDbContext db,
        int moduleId,
        int actorUserId,
        string displayName,
        string description,
        string icon,
        string version,
        IReadOnlyCollection<UserRole> roles,
        bool isLicensed,
        bool isEnabled,
        int sortOrder)
    {
        var actor = await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "SYSTEM_MODULES", "update a module", ModuleAdminRoles);

        var module = await db.SystemModules
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.ModuleID == moduleId)
            ?? throw new InvalidOperationException("Module not found.");

        var before = ModuleSnapshot(module);

        if (module.IsBuiltIn && module.IsEnabled && !isEnabled &&
            module.Features.Any(f => f.IsBuiltIn && IsModuleManagerRoute(f.Route)))
        {
            throw new InvalidOperationException(
                "The module that owns Module Manager must stay enabled so this screen remains reachable.");
        }

        if (!module.IsBuiltIn)
        {
            displayName = (displayName ?? string.Empty).Trim();
            if (displayName.Length < 3)
                throw new InvalidOperationException("Module name must be at least 3 characters.");
            if (roles.Count == 0)
                throw new InvalidOperationException("Select at least one role that can open this module.");

            await EnsureDisplayNameAvailableAsync(db, displayName, moduleId);
            module.DisplayName = displayName;
            module.Icon = NormalizeIcon(icon);
            module.Version = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim();
            module.AllowedRoles = JoinRoles(roles);
            module.SortOrder = Math.Max(0, sortOrder);
        }
        else
        {
            // Built-in identity and the compiled role matrix stay authoritative.
            // Operators may still curate the description and commercial switches.
            module.Description = (description ?? string.Empty).Trim();
            module.SortOrder = Math.Max(0, sortOrder);
        }

        module.Description = (description ?? string.Empty).Trim();
        module.IsLicensed = isLicensed;
        module.IsEnabled = isEnabled;
        module.UpdatedAt = DateTime.UtcNow;
        module.UpdatedBy = actor.UserName;

        await db.SaveChangesAsync();
        await RecordAuditAsync(db, actorUserId, "SYSTEM_MODULES", module.ModuleID, AuditActionType.Update,
            before, ModuleSnapshot(module));
    }

    public static async Task SetModuleEnabledAsync(
        IFinLedgerDbContext db,
        int moduleId,
        bool isEnabled,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "SYSTEM_MODULES", "toggle a module", ModuleAdminRoles);

        var module = await db.SystemModules
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.ModuleID == moduleId)
            ?? throw new InvalidOperationException("Module not found.");

        if (module.IsBuiltIn &&
            string.Equals(module.ModuleCode, "MOD_WORKSPACE", StringComparison.OrdinalIgnoreCase) &&
            !isEnabled)
        {
            throw new InvalidOperationException(
                "The Workspace dashboard module is required and cannot be disabled.");
        }

        if (module.IsBuiltIn && !isEnabled &&
            module.Features.Any(f => f.IsBuiltIn && IsModuleManagerRoute(f.Route)))
        {
            throw new InvalidOperationException(
                "The module that owns Module Manager must stay enabled so this screen remains reachable.");
        }

        var before = ModuleSnapshot(module);
        module.IsEnabled = isEnabled;
        module.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "SYSTEM_MODULES", module.ModuleID, AuditActionType.Update,
            before, ModuleSnapshot(module));
    }

    public static async Task DeleteCustomModuleAsync(
        IFinLedgerDbContext db,
        int moduleId,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "SYSTEM_MODULES", "delete a module", ModuleAdminRoles);

        var module = await db.SystemModules
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.ModuleID == moduleId)
            ?? throw new InvalidOperationException("Module not found.");

        if (module.IsBuiltIn)
            throw new InvalidOperationException("Built-in modules cannot be deleted; disable them instead.");

        if (await db.ModuleTables.AnyAsync(t => t.ModuleID == moduleId))
            throw new InvalidOperationException(
                "This module owns runtime data tables. Disable the module instead so the tables and their data are preserved.");

        var before = ModuleSnapshot(module);
        db.SystemModules.Remove(module);
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "SYSTEM_MODULES", moduleId, AuditActionType.Delete,
            before, newValues: null);
    }

    // ---------------------------------------------------------------------
    // Feature administration
    // ---------------------------------------------------------------------

    public static async Task<int> AddFeatureAsync(
        IFinLedgerDbContext db,
        int moduleId,
        int actorUserId,
        string title,
        string description,
        string? route,
        string? externalUrl,
        string? owner,
        int sortOrder,
        bool isEnabled)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "MODULE_FEATURES", "add a module feature", ModuleAdminRoles);

        var module = await db.SystemModules
            .Include(m => m.Features)
            .FirstOrDefaultAsync(m => m.ModuleID == moduleId)
            ?? throw new InvalidOperationException("Module not found.");

        title = (title ?? string.Empty).Trim();
        if (title.Length < 2)
            throw new InvalidOperationException("Feature title must be at least 2 characters.");

        if (module.Features.Any(f =>
                string.Equals(f.Title, title, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("That feature title already exists in this module.");
        }

        route = (route ?? string.Empty).Trim();
        externalUrl = NormalizeUrl(externalUrl);

        if (route.Length > 0 &&
            module.Features.Any(f => string.Equals(f.Route, route, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("That route is already used by another feature in this module.");
        }

        var feature = new ModuleFeature
        {
            ModuleID = module.ModuleID,
            Title = title,
            Description = (description ?? string.Empty).Trim(),
            Route = route.Length == 0 ? null : route,
            ExternalUrl = externalUrl,
            Owner = string.IsNullOrWhiteSpace(owner) ? null : owner.Trim(),
            SortOrder = sortOrder,
            IsEnabled = isEnabled,
            IsBuiltIn = false,
            CreatedAt = DateTime.UtcNow
        };

        module.Features.Add(feature);
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "MODULE_FEATURES", feature.FeatureID, AuditActionType.Insert,
            oldValues: null, newValues: FeatureSnapshot(feature));

        return feature.FeatureID;
    }

    public static async Task UpdateFeatureAsync(
        IFinLedgerDbContext db,
        int featureId,
        int actorUserId,
        string title,
        string description,
        string? route,
        string? externalUrl,
        string? owner,
        int sortOrder,
        bool isEnabled)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "MODULE_FEATURES", "update a module feature", ModuleAdminRoles);

        var feature = await db.ModuleFeatures
            .Include(f => f.Module)
            .ThenInclude(m => m.Features)
            .FirstOrDefaultAsync(f => f.FeatureID == featureId)
            ?? throw new InvalidOperationException("Feature not found.");

        if (feature.IsBuiltIn)
            throw new InvalidOperationException(
                "Built-in menu items are defined by the application. Disable the item instead.");

        title = (title ?? string.Empty).Trim();
        if (title.Length < 2)
            throw new InvalidOperationException("Feature title must be at least 2 characters.");

        if (feature.Module.Features.Any(f =>
                f.FeatureID != featureId &&
                string.Equals(f.Title, title, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("That feature title already exists in this module.");
        }

        route = (route ?? string.Empty).Trim();
        if (route.Length > 0 &&
            feature.Module.Features.Any(f =>
                f.FeatureID != featureId &&
                string.Equals(f.Route, route, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("That route is already used by another feature in this module.");
        }

        var before = FeatureSnapshot(feature);
        feature.Title = title;
        feature.Description = (description ?? string.Empty).Trim();
        feature.Route = route.Length == 0 ? null : route;
        feature.ExternalUrl = NormalizeUrl(externalUrl);
        feature.Owner = string.IsNullOrWhiteSpace(owner) ? null : owner.Trim();
        feature.SortOrder = sortOrder;
        feature.IsEnabled = isEnabled;

        await db.SaveChangesAsync();
        await RecordAuditAsync(db, actorUserId, "MODULE_FEATURES", feature.FeatureID, AuditActionType.Update,
            before, FeatureSnapshot(feature));
    }

    public static async Task SetFeatureEnabledAsync(
        IFinLedgerDbContext db,
        int featureId,
        bool isEnabled,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "MODULE_FEATURES", "toggle a module feature", ModuleAdminRoles);

        var feature = await db.ModuleFeatures.FirstOrDefaultAsync(f => f.FeatureID == featureId)
            ?? throw new InvalidOperationException("Feature not found.");

        if (feature.IsBuiltIn && IsModuleManagerRoute(feature.Route) && !isEnabled)
        {
            throw new InvalidOperationException(
                "Module Manager must stay enabled so this screen remains reachable.");
        }

        var before = FeatureSnapshot(feature);
        feature.IsEnabled = isEnabled;
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "MODULE_FEATURES", feature.FeatureID, AuditActionType.Update,
            before, FeatureSnapshot(feature));
    }

    public static async Task DeleteFeatureAsync(
        IFinLedgerDbContext db,
        int featureId,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            db, actorUserId, "MODULE_FEATURES", "delete a module feature", ModuleAdminRoles);

        var feature = await db.ModuleFeatures.FirstOrDefaultAsync(f => f.FeatureID == featureId)
            ?? throw new InvalidOperationException("Feature not found.");

        if (feature.IsBuiltIn)
            throw new InvalidOperationException(
                "Built-in menu items cannot be deleted. Disable the item instead.");

        var before = FeatureSnapshot(feature);
        db.ModuleFeatures.Remove(feature);
        await db.SaveChangesAsync();

        await RecordAuditAsync(db, actorUserId, "MODULE_FEATURES", featureId, AuditActionType.Delete,
            before, newValues: null);
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    public static IReadOnlyList<UserRole> ParseRoles(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return Array.Empty<UserRole>();

        var roles = new List<UserRole>();
        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<UserRole>(part, ignoreCase: true, out var role) && !roles.Contains(role))
                roles.Add(role);
        }

        return roles;
    }

    public static string JoinRoles(IEnumerable<UserRole> roles) =>
        string.Join(",", roles.Distinct().OrderBy(r => r));

    /// <summary>Generates the stable code shown in the Module Manager.</summary>
    public static string BuildCode(string displayName)
    {
        var raw = (displayName ?? string.Empty).Trim().ToUpperInvariant();
        var chars = raw.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var slug = new string(chars).Trim('_');
        while (slug.Contains("__", StringComparison.Ordinal))
            slug = slug.Replace("__", "_", StringComparison.Ordinal);

        if (slug.Length == 0) slug = "MODULE";
        if (!char.IsLetter(slug[0])) slug = "M_" + slug;
        if (slug.Length > 56) slug = slug[..56].TrimEnd('_');

        return "CUSTOM_" + slug;
    }

    private static ModuleInfo ToInfo(SystemModule module) => new(
        module.ModuleID,
        module.ModuleCode,
        module.DisplayName,
        module.Description,
        module.Icon,
        module.Version,
        module.IsLicensed,
        module.IsEnabled,
        module.IsBuiltIn,
        module.SortOrder,
        ParseRoles(module.AllowedRoles),
        module.Features
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ModuleFeatureInfo(
                f.FeatureID,
                f.Title,
                f.Description,
                f.Route,
                f.ExternalUrl,
                f.Owner,
                f.SortOrder,
                f.IsEnabled,
                f.IsBuiltIn))
            .ToList(),
        module.UpdatedAt,
        module.UpdatedBy);

    private static VectorIconKind ParseIcon(string? value) =>
        Enum.TryParse<VectorIconKind>(value, ignoreCase: true, out var icon)
            ? icon
            : VectorIconKind.Sliders;

    private static bool IsModuleManagerRoute(string? route) =>
        string.Equals(route, "Module Manager", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeIcon(string? value) => ParseIcon(value).ToString();

    private static string? NormalizeUrl(string? value)
    {
        var url = (value ?? string.Empty).Trim();
        if (url.Length == 0) return null;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("External URL must be an absolute http(s) link.");
        }

        return uri.ToString();
    }

    private static async Task EnsureDisplayNameAvailableAsync(
        IFinLedgerDbContext db,
        string displayName,
        int? exceptModuleId = null)
    {
        if (ReservedScreenNames.Contains(displayName, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "That name is already used by a built-in screen. Choose a distinct module name.");

        var lower = displayName.ToLowerInvariant();
        var id = exceptModuleId ?? 0;
        if (await db.SystemModules.AnyAsync(m =>
                m.ModuleID != id &&
                m.DisplayName.ToLower() == lower))
        {
            throw new InvalidOperationException("A module with that name already exists.");
        }
    }

    private static async Task<string> BuildUniqueCodeAsync(IFinLedgerDbContext db, string displayName)
    {
        var candidate = BuildCode(displayName);
        var suffix = 1;
        while (await db.SystemModules.AnyAsync(m => m.ModuleCode == candidate))
        {
            suffix++;
            var baseCode = BuildCode(displayName);
            candidate = baseCode.Length > 55
                ? $"{baseCode[..55]}_{suffix}"
                : $"{baseCode}_{suffix}";
        }
        return candidate;
    }

    private static async Task<int> NextSortOrderAsync(IFinLedgerDbContext db)
    {
        var max = await db.SystemModules.MaxAsync(m => (int?)m.SortOrder) ?? 0;
        return max + 10;
    }

    private static async Task RecordAuditAsync(
        IFinLedgerDbContext db,
        int actorUserId,
        string entityName,
        int entityId,
        AuditActionType action,
        string? oldValues,
        string? newValues)
    {
        db.AuditLogs.Add(new AuditLog
        {
            EntityName = entityName,
            EntityID = entityId.ToString(),
            ActionType = action,
            UserID = actorUserId,
            OldValues = oldValues,
            NewValues = newValues
        });
        await db.SaveChangesAsync();
    }

    private static string ModuleSnapshot(SystemModule module) => JsonSerializer.Serialize(new
    {
        module.ModuleCode,
        module.DisplayName,
        module.Description,
        module.Icon,
        module.Version,
        module.IsLicensed,
        module.IsEnabled,
        module.SortOrder,
        module.AllowedRoles
    });

    private static string FeatureSnapshot(ModuleFeature feature) => JsonSerializer.Serialize(new
    {
        feature.ModuleID,
        feature.Title,
        feature.Description,
        feature.Route,
        feature.ExternalUrl,
        feature.Owner,
        feature.SortOrder,
        feature.IsEnabled
    });
}
