using FinLedger.Domain.Enums;

namespace FinLedger.Domain.Entities;

public class Department
{
    public int DepartmentID { get; set; }
    public string DepartmentCode { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public RecordStatus Status { get; set; } = RecordStatus.Active;
}

public class User
{
    public int UserID { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public int? DepartmentID { get; set; }
    public Department? Department { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;
    public int FailedAttempts { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public string ThemePreference { get; set; } = "dark";
}

public class FiscalPeriod
{
    public int PeriodID { get; set; }
    public string PeriodName { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FiscalPeriodStatus Status { get; set; } = FiscalPeriodStatus.Open;
}

public class AuditLog
{
    public int LogID { get; set; }
    public string EntityName { get; set; } = string.Empty;
    public string EntityID { get; set; } = string.Empty;
    public AuditActionType ActionType { get; set; }
    public int UserID { get; set; }
    public User User { get; set; } = null!;
    public DateTime DateRecorded { get; set; } = DateTime.UtcNow;
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
}
