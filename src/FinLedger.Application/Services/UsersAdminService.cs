using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class UsersAdminService
{
    private readonly IFinLedgerDbContext _db;
    public UsersAdminService(IFinLedgerDbContext db) => _db = db;

    public async Task<User> CreateAsync(string userName, string fullName, string email, UserRole role, int? departmentId, string password, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "create user");

        userName = (userName ?? string.Empty).Trim();
        fullName = (fullName ?? string.Empty).Trim();
        email = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Username, Full Name, and Password are required.");
        if (userName.Length > 50)
            throw new InvalidOperationException("Username must be 50 characters or less.");
        if (fullName.Length > 100)
            throw new InvalidOperationException("Full Name must be 100 characters or less.");
        if (email.Length > 100)
            throw new InvalidOperationException("Email must be 100 characters or less.");
        if (await _db.Users.AnyAsync(u => u.UserName == userName))
            throw new InvalidOperationException("This username already exists. Please choose a different username.");
        await EnsureDepartmentIsActiveAsync(departmentId);

        var u = new User
        {
            UserName = userName,
            FullName = fullName,
            Email = email,
            Role = role,
            DepartmentID = departmentId,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Status = RecordStatus.Active
        };
        _db.Users.Add(u);
        await _db.SaveChangesAsync();
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = u.UserID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new { u.UserName, u.FullName, Role = role.ToString(), u.DepartmentID })
        });
        await _db.SaveChangesAsync();
        return u;
    }

    public async Task<User> UpdateAsync(int userId, string fullName, string email, UserRole role, int? departmentId, string? newPassword, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "update user");

        fullName = (fullName ?? string.Empty).Trim();
        email = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(fullName))
            throw new InvalidOperationException("Full Name is required.");
        if (fullName.Length > 100)
            throw new InvalidOperationException("Full Name must be 100 characters or less.");
        if (email.Length > 100)
            throw new InvalidOperationException("Email must be 100 characters or less.");
        if (!string.IsNullOrWhiteSpace(newPassword) && newPassword.Length < 6)
            throw new InvalidOperationException("A new password must be at least 6 characters.");

        var u = await _db.Users.FirstOrDefaultAsync(x => x.UserID == userId)
            ?? throw new InvalidOperationException("User not found.");
        await EnsureDepartmentIsActiveAsync(departmentId);
        await EnsureAnotherActiveSuperAdminRemainsAsync(u, role, u.Status, "change this user's role");

        var oldSnap = JsonSerializer.Serialize(new
        {
            u.UserName,
            u.FullName,
            u.Email,
            Role = u.Role.ToString(),
            u.DepartmentID,
            Status = u.Status.ToString()
        });

        u.FullName = fullName;
        u.Email = email;
        u.Role = role;
        u.DepartmentID = departmentId;
        if (!string.IsNullOrWhiteSpace(newPassword))
            u.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = u.UserID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = oldSnap,
            NewValues = JsonSerializer.Serialize(new
            {
                u.UserName,
                u.FullName,
                u.Email,
                Role = role.ToString(),
                u.DepartmentID,
                Status = u.Status.ToString(),
                PasswordChanged = !string.IsNullOrWhiteSpace(newPassword)
            })
        });
        await _db.SaveChangesAsync();
        return u;
    }

    public async Task ToggleStatusAsync(int userId, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "change user status");

        if (userId == actorUserId)
            throw new InvalidOperationException("You cannot change the status of your own account.");
        var u = await _db.Users.FirstOrDefaultAsync(x => x.UserID == userId)
            ?? throw new InvalidOperationException("User not found.");
        var oldS = u.Status;
        var target = u.Status == RecordStatus.Active ? RecordStatus.Inactive : RecordStatus.Active;
        await EnsureAnotherActiveSuperAdminRemainsAsync(u, u.Role, target, "deactivate this user");

        u.Status = target;
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = u.UserID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { Status = oldS.ToString() }),
            NewValues = JsonSerializer.Serialize(new { Status = u.Status.ToString() })
        });
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Clears a temporary sign-in lock. Returns <c>false</c> when the account was
    /// not locked, so the UI can explain that there was nothing to unlock instead
    /// of silently doing nothing.
    /// </summary>
    public async Task<bool> UnlockAsync(int userId, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "unlock user");

        var u = await _db.Users.FirstOrDefaultAsync(x => x.UserID == userId)
            ?? throw new InvalidOperationException("User not found.");

        var wasLocked = u.LockedUntil.HasValue || u.FailedAttempts > 0;
        if (!wasLocked)
            return false;

        u.FailedAttempts = 0;
        u.LockedUntil = null;
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = u.UserID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            NewValues = "{\"Unlocked\":true}"
        });
        await _db.SaveChangesAsync();
        return true;
    }

    private async Task EnsureAdministratorAsync(int actorUserId, string action)
    {
        var actor = await _db.Users.FirstOrDefaultAsync(u => u.UserID == actorUserId)
            ?? throw new InvalidOperationException("Acting administrator not found.");

        if (actor.Status == RecordStatus.Active && actor.Role == UserRole.SuperAdmin)
            return;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = actorUserId.ToString(),
            ActionType = AuditActionType.UnauthorizedWrite,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                reason = $"Non-administrator attempted to {action}.",
                role = actor.Role.ToString(),
                status = actor.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();
        throw new InvalidOperationException("Only an active SuperAdmin can manage users.");
    }

    private async Task EnsureDepartmentIsActiveAsync(int? departmentId)
    {
        if (departmentId is null)
            return;

        var isActive = await _db.Departments.AnyAsync(d =>
            d.DepartmentID == departmentId.Value && d.Status == RecordStatus.Active);
        if (!isActive)
            throw new InvalidOperationException("The selected department is not active.");
    }

    private async Task EnsureAnotherActiveSuperAdminRemainsAsync(
        User target,
        UserRole targetRole,
        RecordStatus targetStatus,
        string action)
    {
        var currentlyActiveSuperAdmin =
            target.Role == UserRole.SuperAdmin && target.Status == RecordStatus.Active;
        var remainsActiveSuperAdmin =
            targetRole == UserRole.SuperAdmin && targetStatus == RecordStatus.Active;

        if (!currentlyActiveSuperAdmin || remainsActiveSuperAdmin)
            return;

        var anotherExists = await _db.Users.AnyAsync(u =>
            u.UserID != target.UserID
            && u.Role == UserRole.SuperAdmin
            && u.Status == RecordStatus.Active);

        if (!anotherExists)
            throw new InvalidOperationException(
                $"Cannot {action}. At least one active SuperAdmin must remain.");
    }
}
