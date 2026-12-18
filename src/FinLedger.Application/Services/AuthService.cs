using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class AuthService
{
    private readonly IFinLedgerDbContext _db;
    public AuthService(IFinLedgerDbContext db) => _db = db;

    public async Task<User> LoginAsync(string userName, string password, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == userName.Trim())
            ?? throw DomainException.Unauthorized();

        if (user.Status != RecordStatus.Active)
            throw DomainException.Forbidden("Account is deactivated.");

        if (user.LockedUntil.HasValue && user.LockedUntil.Value > now)
            throw DomainException.Forbidden("Account locked after 5 failed attempts. Try again later.");

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            user.FailedAttempts++;
            if (user.FailedAttempts >= 5)
                user.LockedUntil = now.AddMinutes(15);

            await _db.SaveChangesAsync();

            if (user.LockedUntil.HasValue)
                throw DomainException.Forbidden("Account locked after 5 failed attempts. Try again later.");

            throw DomainException.Unauthorized();
        }

        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "USERS",
            EntityID = user.UserID.ToString(),
            ActionType = AuditActionType.Login,
            UserID = user.UserID,
            DateRecorded = now,
            NewValues = JsonSerializer.Serialize(new { user.UserName, Role = user.Role.ToString() })
        });

        await _db.SaveChangesAsync();
        return user;
    }

    public async Task EnforceAccessAsync(User user, bool isWrite, params UserRole[] allowed)
    {
        if (user.Status != RecordStatus.Active)
            throw DomainException.Forbidden("Your account is inactive.");

        if (isWrite && user.Role == UserRole.Auditor)
        {
            await RecordDeniedWriteAsync(
                user,
                "Auditor role is strictly read-only.",
                allowed);
            throw DomainException.Forbidden("Auditor role is strictly read-only.");
        }

        if (!allowed.Contains(user.Role))
        {
            if (isWrite)
            {
                await RecordDeniedWriteAsync(
                    user,
                    $"Role {user.Role} is not permitted to perform this write operation.",
                    allowed);
            }

            throw DomainException.Forbidden("You do not have permission for this action.");
        }
    }

    private async Task RecordDeniedWriteAsync(
        User user,
        string reason,
        IReadOnlyCollection<UserRole> allowedRoles)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SECURITY_POLICY",
            EntityID = user.UserID.ToString(),
            ActionType = AuditActionType.UnauthorizedWrite,
            UserID = user.UserID,
            NewValues = JsonSerializer.Serialize(new
            {
                reason,
                role = user.Role.ToString(),
                allowedRoles = allowedRoles.Select(r => r.ToString()).ToArray()
            })
        });
        await _db.SaveChangesAsync();
    }
}