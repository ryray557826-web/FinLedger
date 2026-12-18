namespace FinLedger.Domain.Enums;

/// <summary>
/// Presentation-neutral icon identifier used by the module registry and the
/// desktop navigation shell. Keeping the enum in the domain layer lets module
/// metadata describe its own icon without taking a dependency on WinForms.
/// </summary>
public enum VectorIconKind
{
    Dashboard, Users, Shield, Lock, Bell, Coins, TrendUp, Target,
    Receipt, Building, Calendar, Scale, Chart, Check, Alert, Book,
    Document, Percent, Refresh, Key, Sliders,
    Plus, Edit, Trash, Power
}
