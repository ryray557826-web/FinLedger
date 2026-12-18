using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class FiscalPeriodService
{
    private readonly IFinLedgerDbContext _db;
    public FiscalPeriodService(IFinLedgerDbContext db) => _db = db;

    public async Task<FiscalPeriod> CreateAsync(string periodName, DateOnly startDate, DateOnly endDate, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "create a fiscal period");

        periodName = (periodName ?? string.Empty).Trim();
        await ValidatePeriodAsync(periodName, startDate, endDate, null);

        var fp = new FiscalPeriod
        {
            PeriodName = periodName,
            StartDate = startDate,
            EndDate = endDate,
            Status = FiscalPeriodStatus.Open
        };
        _db.FiscalPeriods.Add(fp);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "FISCAL_PERIODS",
            EntityID = fp.PeriodID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = JsonSerializer.Serialize(new
            {
                fp.PeriodName,
                fp.StartDate,
                fp.EndDate,
                Status = fp.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();
        return fp;
    }

    public async Task<FiscalPeriod> UpdateAsync(
        int periodId,
        string periodName,
        DateOnly startDate,
        DateOnly endDate,
        int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "update a fiscal period");

        var fp = await _db.FiscalPeriods.FirstOrDefaultAsync(x => x.PeriodID == periodId)
            ?? throw new InvalidOperationException("Fiscal period not found.");

        if (fp.Status == FiscalPeriodStatus.Locked)
            throw new InvalidOperationException(
                "Locked fiscal periods cannot be edited. Re-open the period first.");

        periodName = (periodName ?? string.Empty).Trim();
        await ValidatePeriodAsync(periodName, startDate, endDate, periodId);

        var datesChanged = fp.StartDate != startDate || fp.EndDate != endDate;
        if (datesChanged)
        {
            var hasPostedEntries = await _db.JournalEntries.AnyAsync(j =>
                j.Status == EntryStatus.Posted
                && j.PostingDate >= fp.StartDate
                && j.PostingDate <= fp.EndDate);
            if (hasPostedEntries)
                throw new InvalidOperationException(
                    "The date range cannot be changed because this period contains posted journal entries.");
        }

        var oldValues = JsonSerializer.Serialize(new
        {
            fp.PeriodName,
            fp.StartDate,
            fp.EndDate,
            Status = fp.Status.ToString()
        });

        fp.PeriodName = periodName;
        fp.StartDate = startDate;
        fp.EndDate = endDate;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "FISCAL_PERIODS",
            EntityID = fp.PeriodID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = oldValues,
            NewValues = JsonSerializer.Serialize(new
            {
                fp.PeriodName,
                fp.StartDate,
                fp.EndDate,
                Status = fp.Status.ToString()
            })
        });
        await _db.SaveChangesAsync();
        return fp;
    }

    public async Task<FiscalPeriod> ToggleLockAsync(int periodId, int actorUserId)
    {
        await EnsureAdministratorAsync(actorUserId, "change a fiscal period lock");

        var fp = await _db.FiscalPeriods.FirstOrDefaultAsync(x => x.PeriodID == periodId)
            ?? throw new InvalidOperationException("Fiscal period not found.");
        var oldStatus = fp.Status;
        var target = fp.Status == FiscalPeriodStatus.Open
            ? FiscalPeriodStatus.Locked
            : FiscalPeriodStatus.Open;
        fp.Status = target;
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "FISCAL_PERIODS",
            EntityID = fp.PeriodID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { Status = oldStatus.ToString() }),
            NewValues = JsonSerializer.Serialize(new { Status = target.ToString() })
        });
        await _db.SaveChangesAsync();
        return fp;
    }

    private async Task ValidatePeriodAsync(
        string periodName,
        DateOnly startDate,
        DateOnly endDate,
        int? excludingPeriodId)
    {
        if (string.IsNullOrWhiteSpace(periodName))
            throw new InvalidOperationException("Period name is required.");
        if (periodName.Length > 50)
            throw new InvalidOperationException("Period name must be 50 characters or less.");
        if (startDate >= endDate)
            throw new InvalidOperationException("Start date must be earlier than end date.");

        if (await _db.FiscalPeriods.AnyAsync(p =>
                p.PeriodName == periodName
                && (!excludingPeriodId.HasValue || p.PeriodID != excludingPeriodId.Value)))
        {
            throw new InvalidOperationException(
                "A fiscal period with this name already exists. Please choose a different name.");
        }

        if (await _db.FiscalPeriods.AnyAsync(p =>
                startDate <= p.EndDate
                && endDate >= p.StartDate
                && (!excludingPeriodId.HasValue || p.PeriodID != excludingPeriodId.Value)))
        {
            throw new InvalidOperationException(
                "This date range overlaps with an existing fiscal period.");
        }
    }

    private async Task EnsureAdministratorAsync(int actorUserId, string action)
    {
        var actor = await _db.Users.FirstOrDefaultAsync(u => u.UserID == actorUserId)
            ?? throw new InvalidOperationException("Acting administrator not found.");

        if (actor.Status == RecordStatus.Active && actor.Role == UserRole.SuperAdmin)
            return;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "FISCAL_PERIODS",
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
        throw new InvalidOperationException("Only an active SuperAdmin can manage fiscal periods.");
    }
}
