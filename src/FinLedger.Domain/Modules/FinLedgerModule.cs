using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Modules;

/// <summary>
/// A single navigable entry contributed by a module. <see cref="Route"/> is the
/// stable screen key used by the desktop shell to resolve the concrete view.
/// </summary>
public record ModuleMenuItem(
    string Id,
    string Title,
    VectorIconKind Icon,
    string Route,
    int Order,
    IReadOnlyCollection<UserRole> Roles);

/// <summary>
/// Contract implemented by every built-in or commercial FinLedger module. The
/// application layer composes these modules into a registry; the desktop shell
/// only consumes registry metadata, so adding a module never requires editing
/// the sidebar array.
/// </summary>
public interface IFinLedgerModule
{
    string ModuleId { get; }
    string DisplayName { get; }
    string Description { get; }
    string Version { get; }
    bool IsLicensed { get; }
    bool IsEnabled { get; }
    IReadOnlyCollection<UserRole> AllowedRoles { get; }
    IReadOnlyList<ModuleMenuItem> MenuItems { get; }
}
