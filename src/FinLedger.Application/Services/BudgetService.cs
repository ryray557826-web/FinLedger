using System.Text.Json;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

/// <summary>
/// Manages department expense budgets and keeps the smart-alert engine in sync
/// whenever budget thresholds or allocations change.
/// </summary>
public class BudgetService
{
    private readonly IFinLedgerDbContext _db;
    private readonly SmartEngineService _smart;

    public BudgetService(IFinLedgerDbContext db, SmartEngineService smart)
    {
        _db = db;
        _smart = smart;
    }

    public async Task<Budget> SaveBudgetAsync(
        int? budgetId,
        int periodId,
        int departmentId,
        int accountId,
        decimal amount,
        int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "BUDGETS", "save a budget", ActorGuard.AccountingWriteRoles);

        if (amount < 0)
            throw DomainException.RuleViolation("Budget amount cannot be negative.");

        var roundedAmount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (roundedAmount != amount)
            throw DomainException.RuleViolation("Budget amount must have at most two decimal places.");

        var period = await _db.FiscalPeriods
            .FirstOrDefaultAsync(p => p.PeriodID == periodId)
            ?? throw DomainException.NotFound("Fiscal period not found.");

        var department = await _db.Departments
            .FirstOrDefaultAsync(d => d.DepartmentID == departmentId)
            ?? throw DomainException.NotFound("Department not found.");
        if (department.Status != RecordStatus.Active)
            throw DomainException.RuleViolation("Budget department must be active.");

        var account = await _db.ChartOfAccounts
            .FirstOrDefaultAsync(a => a.AccountID == accountId)
            ?? throw DomainException.NotFound("Account not found.");
        if (account.AccountType != AccountType.Expense)
            throw DomainException.RuleViolation("Budgets can only be set on expense accounts.");
        if (account.Status != RecordStatus.Active)
            throw DomainException.RuleViolation("Budget account must be active.");

        var existingForKey = await _db.Budgets.FirstOrDefaultAsync(b =>
            b.PeriodID == periodId
            && b.DepartmentID == departmentId
            && b.AccountID == accountId);

        Budget budget;
        var isNew = false;

        if (budgetId.HasValue)
        {
            budget = await _db.Budgets
                .FirstOrDefaultAsync(b => b.BudgetID == budgetId.Value)
                ?? throw DomainException.NotFound("Budget not found.");

            if (existingForKey is not null && existingForKey.BudgetID != budget.BudgetID)
                throw DomainException.RuleViolation(
                    "A budget already exists for this period, department, and account.");
        }
        else if (existingForKey is not null)
        {
            budget = existingForKey;
        }
        else
        {
            budget = new Budget();
            _db.Budgets.Add(budget);
            isNew = true;
        }

        var previousValues = new
        {
            budget.PeriodID,
            budget.DepartmentID,
            budget.AccountID,
            budget.BudgetAmount
        };

        budget.PeriodID = periodId;
        budget.DepartmentID = departmentId;
        budget.AccountID = accountId;
        budget.BudgetAmount = roundedAmount;

        await using var tx = await _db.Database.BeginTransactionAsync();

        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BUDGETS",
            EntityID = budget.BudgetID.ToString(),
            ActionType = isNew ? AuditActionType.Insert : AuditActionType.Update,
            UserID = userId,
            OldValues = isNew ? null : JsonSerializer.Serialize(previousValues),
            NewValues = JsonSerializer.Serialize(new
            {
                budget.PeriodID,
                budget.DepartmentID,
                budget.AccountID,
                budget.BudgetAmount
            })
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        await EvaluateAfterBudgetChangeAsync(period);
        return budget;
    }

    public async Task<int> CopyFromPreviousPeriodAsync(int targetPeriodId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "BUDGETS", "copy budgets from the previous period", ActorGuard.AccountingWriteRoles);

        var target = await _db.FiscalPeriods
            .FirstOrDefaultAsync(p => p.PeriodID == targetPeriodId)
            ?? throw DomainException.NotFound("Target fiscal period not found.");

        var prior = await _db.FiscalPeriods
            .Where(p => p.StartDate < target.StartDate)
            .OrderByDescending(p => p.StartDate)
            .FirstOrDefaultAsync()
            ?? throw DomainException.RuleViolation("No previous fiscal period to copy budgets from.");

        var sourceBudgets = await _db.Budgets
            .Where(b => b.PeriodID == prior.PeriodID)
            .ToListAsync();

        if (sourceBudgets.Count == 0)
            throw DomainException.RuleViolation(
                $"Previous period {prior.PeriodName} has no budgets to copy.");

        var existingKeys = (await _db.Budgets
                .Where(b => b.PeriodID == targetPeriodId)
                .Select(b => new { b.AccountID, b.DepartmentID })
                .ToListAsync())
            .Select(b => (b.AccountID, b.DepartmentID))
            .ToHashSet();

        var copied = 0;
        foreach (var source in sourceBudgets)
        {
            if (!existingKeys.Add((source.AccountID, source.DepartmentID)))
                continue;

            _db.Budgets.Add(new Budget
            {
                PeriodID = targetPeriodId,
                AccountID = source.AccountID,
                DepartmentID = source.DepartmentID,
                BudgetAmount = source.BudgetAmount
            });
            copied++;
        }

        if (copied == 0)
            return 0;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BUDGETS",
            EntityID = targetPeriodId.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = userId,
            NewValues = JsonSerializer.Serialize(new
            {
                TargetPeriod = target.PeriodName,
                SourcePeriod = prior.PeriodName,
                CopiedCount = copied
            })
        });

        await _db.SaveChangesAsync();
        await EvaluateAfterBudgetChangeAsync(target);
        return copied;
    }

    public async Task DeleteBudgetAsync(int budgetId, int userId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, userId, "BUDGETS", "delete a budget", ActorGuard.AccountingWriteRoles);

        var budget = await _db.Budgets
            .FirstOrDefaultAsync(b => b.BudgetID == budgetId)
            ?? throw DomainException.NotFound("Budget not found.");

        _db.Budgets.Remove(budget);
        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "BUDGETS",
            EntityID = budget.BudgetID.ToString(),
            ActionType = AuditActionType.Delete,
            UserID = userId,
            OldValues = JsonSerializer.Serialize(new
            {
                budget.PeriodID,
                budget.DepartmentID,
                budget.AccountID,
                budget.BudgetAmount
            })
        });

        await _db.SaveChangesAsync();
    }

    private async Task EvaluateAfterBudgetChangeAsync(FiscalPeriod period)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var evaluationDate = today < period.StartDate
            ? period.StartDate
            : today > period.EndDate
                ? period.EndDate
                : today;

        await _smart.EvaluateAllAsync(period.PeriodID, evaluationDate);
    }
}
