using System.Text.Json;
using FinLedger.Application.DTOs;
using FinLedger.Application.Interfaces;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Application.Services;

public class SmartEngineService
{
    private readonly IFinLedgerDbContext _db;
    public SmartEngineService(IFinLedgerDbContext db) => _db = db;

    public static RegressionResult ComputeLinearRegression(IReadOnlyList<decimal> values)
    {
        int n = values.Count;
        if (n == 0) return new RegressionResult(0, 0, 0, 0m, null, true, InsufficientData: true);
        if (n == 1)
        {
            var val = Math.Max(0m, values[0]);
            return new RegressionResult(1, 0, (double)val, val, null, true, InsufficientData: true);
        }

        double sx = 0, sy = 0, sxy = 0, sx2 = 0;
        for (int i = 0; i < n; i++)
        {
            double x = i + 1;
            double y = (double)values[i];
            sx += x; sy += y; sxy += x * y; sx2 += x * x;
        }

        double denom = n * sx2 - sx * sx;
        double slope = denom == 0 ? 0 : (n * sxy - sx * sy) / denom;
        double meanX = sx / n, meanY = sy / n;
        double intercept = meanY - slope * meanX;
        decimal projection = Math.Max(0m, Math.Round((decimal)(intercept + slope * (n + 1)), 2));

        double? rSq = null;
        if (n >= 3)
        {
            double ssRes = 0, ssTot = 0;
            for (int i = 0; i < n; i++)
            {
                double x = i + 1;
                double y = (double)values[i];
                double yHat = intercept + slope * x;
                ssRes += Math.Pow(y - yHat, 2);
                ssTot += Math.Pow(y - meanY, 2);
            }
            rSq = ssTot == 0 ? 1.0 : Math.Round(1.0 - ssRes / ssTot, 4);
        }

        return new RegressionResult(n, Math.Round(slope, 2), Math.Round(intercept, 2), projection, rSq, rSq is null || rSq < 0.5);
    }

    public async Task<decimal> GetActualSpendAsync(int accountId, int departmentId, DateOnly start, DateOnly end) =>
        await _db.JournalLines
            .Where(l => l.JournalEntry.Status == EntryStatus.Posted
                && l.AccountID == accountId && l.DepartmentID == departmentId
                && l.JournalEntry.PostingDate >= start && l.JournalEntry.PostingDate <= end)
            .SumAsync(l => l.Debit - l.Credit);

    private async Task<Dictionary<string, (string Label, string Source, decimal Total, List<(string Doc, decimal Amt)> Txs)>>
        GetPeriodDriversAsync(int accountId, int departmentId, DateOnly start, DateOnly end)
    {
        var lines = await _db.JournalLines
            .Include(l => l.JournalEntry)
            .Where(l => l.JournalEntry.Status == EntryStatus.Posted
                && l.AccountID == accountId && l.DepartmentID == departmentId
                && l.JournalEntry.PostingDate >= start && l.JournalEntry.PostingDate <= end)
            .ToListAsync();

        var jeIds = lines.Select(l => l.JournalEntryID).Distinct().ToList();
        var bills = await _db.Bills.Include(b => b.Vendor).Where(b => b.JournalEntryID != null && jeIds.Contains(b.JournalEntryID.Value)).ToDictionaryAsync(b => b.JournalEntryID!.Value);
        var claims = await _db.ExpenseClaims.Include(c => c.User).Where(c => c.JournalEntryID != null && jeIds.Contains(c.JournalEntryID.Value)).ToDictionaryAsync(c => c.JournalEntryID!.Value);

        var dict = new Dictionary<string, (string Label, string Source, decimal Total, List<(string Doc, decimal Amt)> Txs)>();
        foreach (var l in lines)
        {
            var amt = l.Debit - l.Credit;
            string key, label, src, doc;
            if (bills.TryGetValue(l.JournalEntryID, out var b))
            {
                key = $"V:{b.VendorID}"; label = b.Vendor.VendorName; src = "VendorBill"; doc = b.BillNumber;
            }
            else if (claims.TryGetValue(l.JournalEntryID, out var c))
            {
                key = $"C:{c.ClaimID}"; label = $"Claim {c.ClaimNumber}"; src = "ExpenseClaim"; doc = c.ClaimNumber;
            }
            else
            {
                key = $"M:{l.JournalEntryID}"; label = l.JournalEntry.EntryNumber; src = "ManualJournal"; doc = l.JournalEntry.EntryNumber;
            }

            if (!dict.TryGetValue(key, out var item))
                item = (label, src, 0m, new List<(string, decimal)>());
            item.Total += amt;
            item.Txs.Add((doc, amt));
            dict[key] = item;
        }
        return dict;
    }

    public async Task<(List<SurgeDriverDto> Top5, decimal PotentialSaving, bool Concentrated)> RankTopCostDriversAsync(
        int accountId, int departmentId, FiscalPeriod current, FiscalPeriod? prior, decimal surgeThreshold = 15m)
    {
        var currMap = await GetPeriodDriversAsync(accountId, departmentId, current.StartDate, current.EndDate);
        var prevMap = prior is not null ? await GetPeriodDriversAsync(accountId, departmentId, prior.StartDate, prior.EndDate) : new();

        var raw = new List<(string Label, string Src, decimal Prior, decimal Curr, decimal Change, string Pct, string Class, List<string> Ev)>();
        decimal sumPos = 0;

        foreach (var k in currMap.Keys.Union(prevMap.Keys))
        {
            var cAmt = currMap.TryGetValue(k, out var cv) ? cv.Total : 0m;
            var pAmt = prevMap.TryGetValue(k, out var pv) ? pv.Total : 0m;
            var chg = cAmt - pAmt;
            if (chg > 0) sumPos += chg;

            var label = currMap.TryGetValue(k, out var c1) ? c1.Label : prevMap[k].Label;
            var src = currMap.TryGetValue(k, out var c2) ? c2.Source : prevMap[k].Source;
            var pct = pAmt == 0 && cAmt > 0 ? "New" : pAmt == 0 ? "0.0%" : $"{(chg / pAmt * 100m):F1}%";
            var cls = (src == "VendorBill" && pAmt > 0 && (chg / pAmt * 100m) > surgeThreshold)
                ? "RecurringVendorSurge"
                : (pAmt == 0 && cAmt > 0 ? "OneOffDiscretionary" : "Other");

            var ev = (currMap.TryGetValue(k, out var evSrc) ? evSrc.Txs : new())
                .OrderByDescending(x => x.Amt).Take(3).Select(x => $"{x.Doc}: ₱{x.Amt:N2}").ToList();

            raw.Add((label, src, pAmt, cAmt, chg, pct, cls, ev));
        }

        var top5 = raw.OrderByDescending(x => x.Change).ThenByDescending(x => x.Curr).Take(5)
            .Select((x, idx) => new SurgeDriverDto(
                idx + 1, x.Label, x.Prior, x.Curr, x.Change, x.Pct,
                sumPos > 0 && x.Change > 0 ? Math.Round(x.Change / sumPos * 100m, 1) : 0m,
                x.Class, x.Ev))
            .ToList();

        var concentrated = top5.Take(3).Sum(d => d.SharePct) >= 60m;
        // New spend with no prior-period history is unconfirmed: keep it visible as a
        // driver, but do not promise it as a "potential saving" until it recurs.
        var saving = raw.Where(x => x.Change > 0 && x.Class == "RecurringVendorSurge").Sum(x => x.Change);
        return (top5, saving, concentrated);
    }

    public async Task<FiscalPeriod?> FindPeriodForDateAsync(DateOnly date) =>
        await _db.FiscalPeriods
            .FirstOrDefaultAsync(p => date >= p.StartDate && date <= p.EndDate);

    public async Task<int> EvaluateForDateAsync(DateOnly asOfDate)
    {
        var period = await FindPeriodForDateAsync(asOfDate);
        if (period is null)
            return 0;

        var evaluationDate = asOfDate < period.StartDate
            ? period.StartDate
            : asOfDate > period.EndDate
                ? period.EndDate
                : asOfDate;

        await EvaluateAllAsync(period.PeriodID, evaluationDate);
        return period.PeriodID;
    }

    public async Task EvaluateAllAsync(int currentPeriodId, DateOnly asOfDate)
    {
        var curr = await _db.FiscalPeriods.FirstOrDefaultAsync(p => p.PeriodID == currentPeriodId);
        if (curr is null) return;
        var prev = await _db.FiscalPeriods.FirstOrDefaultAsync(p => p.EndDate == curr.StartDate.AddDays(-1));
        var rules = await _db.AlertRules
            .Where(r => r.Status == RecordStatus.Active)
            .OrderBy(r => r.RuleID)
            .ToListAsync();
        var users = await _db.Users
            .Where(u => u.Status == RecordStatus.Active)
            .Select(u => new { u.UserID, u.Role })
            .ToListAsync();

        List<AlertRule> RulesOf(AlertRuleKind kind) =>
            rules.Where(r => r.RuleKind == kind).ToList();

        async Task RaiseAsync(AlertRule rule, string msg, object details)
        {
            var role = Enum.TryParse<UserRole>(rule.TargetRole, true, out var parsed)
                ? parsed
                : UserRole.FinanceManager;
            var recipients = users.Where(u => u.Role == role).Select(u => u.UserID).ToList();

            // Fall back to finance managers when a role has no active user, so a
            // misconfigured target never makes an alert silently disappear.
            if (recipients.Count == 0)
            {
                recipients = users
                    .Where(u => u.Role == UserRole.FinanceManager)
                    .Select(u => u.UserID)
                    .ToList();
            }

            var json = JsonSerializer.Serialize(details);
            foreach (var uid in recipients)
            {
                // Deduplicate on rule + user + headline regardless of dismissal state.
                // A dismissed alert must stay dismissed instead of being re-created on
                // the next 15-minute background evaluation cycle.
                if (!await _db.SystemAlerts.AnyAsync(a => a.RuleID == rule.RuleID && a.UserID == uid && a.Message == msg))
                    _db.SystemAlerts.Add(new SystemAlert { RuleID = rule.RuleID, UserID = uid, Message = msg, DetailsAndSuggestions = json });
            }
        }

        // 1. QoQ Cost Surge — one pass per configured threshold.
        var surgeRules = RulesOf(AlertRuleKind.CostSurgeQoQ);
        if (surgeRules.Count > 0)
        {
            var pairs = await _db.JournalLines
                .Where(l => l.JournalEntry.Status == EntryStatus.Posted && l.DepartmentID != null && l.Account.AccountType == AccountType.Expense
                    && l.JournalEntry.PostingDate >= curr.StartDate && l.JournalEntry.PostingDate <= curr.EndDate)
                .Select(l => new { l.AccountID, l.Account.AccountCode, l.Account.AccountName, DeptID = l.DepartmentID!.Value, l.Department!.DepartmentCode, l.Department.DepartmentName })
                .Distinct().ToListAsync();

            foreach (var p in pairs)
            {
                var cSpend = await GetActualSpendAsync(p.AccountID, p.DeptID, curr.StartDate, curr.EndDate);
                var pSpend = prev is null ? 0m : await GetActualSpendAsync(p.AccountID, p.DeptID, prev.StartDate, prev.EndDate);
                var isNew = pSpend == 0 && cSpend > 0;
                var qoq = pSpend > 0 ? Math.Round((cSpend - pSpend) / pSpend * 100m, 1) : 0m;

                foreach (var surgeRule in surgeRules)
                {
                    if (!isNew && qoq <= surgeRule.ThresholdValue)
                        continue;

                    var (top5, saving, concentrated) = await RankTopCostDriversAsync(
                        p.AccountID, p.DeptID, curr, prev, surgeRule.ThresholdValue);
                    var msg = $"Cost Surge ({curr.PeriodName}): {p.DepartmentName} - {p.AccountName} ({(isNew ? "New" : $"+{qoq:F1}% QoQ")})";
                    await RaiseAsync(surgeRule, msg, new
                    {
                        scope = new { period = curr.PeriodName, account = p.AccountCode, department = p.DepartmentCode },
                        metrics = new { current = cSpend, prior = pSpend, qoqPct = isNew ? (decimal?)null : qoq, isNew, potentialSaving = saving },
                        topDrivers = top5,
                        suggestions = new[]
                        {
                            concentrated ? "Top 3 drivers account for >= 60% of the surge—focus review there first." : "Review top cost drivers.",
                            $"Potential saving if recurring & one-off surges are addressed: ₱{saving:N2}."
                        }
                    });
                }
            }
        }

        // 2. Budget Warning / Exceeded — every configured threshold is evaluated
        // so a SuperAdmin can add extra early-warning bands without code changes.
        var exRules = RulesOf(AlertRuleKind.BudgetExceeded);
        var warnRules = RulesOf(AlertRuleKind.BudgetWarning);
        var budgets = await _db.Budgets.Include(b => b.Account).Include(b => b.Department)
            .Where(b => b.PeriodID == curr.PeriodID && b.BudgetAmount > 0).ToListAsync();
        var daysLeft = Math.Max(1, curr.EndDate.DayNumber - asOfDate.DayNumber + 1);

        foreach (var b in budgets)
        {
            // As-of evaluation must not include postings dated after the evaluation
            // date; only a period-close run should see the full period.
            var actualEnd = asOfDate < curr.EndDate ? asOfDate : curr.EndDate;
            if (actualEnd < curr.StartDate) actualEnd = curr.StartDate;
            var actual = await GetActualSpendAsync(b.AccountID, b.DepartmentID, curr.StartDate, actualEnd);
            var usedPct = Math.Round(actual / b.BudgetAmount * 100m, 1);

            foreach (var exRule in exRules)
            {
                if (usedPct < exRule.ThresholdValue) continue;

                var msg = $"Budget Exceeded ({usedPct:F1}%): {b.Department.DepartmentName} - {b.Account.AccountName}";
                await RaiseAsync(exRule, msg, new
                {
                    scope = new { period = curr.PeriodName, account = b.Account.AccountCode, department = b.Department.DepartmentCode },
                    metrics = new { budget = b.BudgetAmount, actual, variance = actual - b.BudgetAmount, usedPct },
                    suggestions = new[] { "Freeze non-essential spend or reallocate from same-department accounts under 60% used." }
                });
            }

            foreach (var warnRule in warnRules)
            {
                if (usedPct < warnRule.ThresholdValue) continue;

                var rem = b.BudgetAmount - actual;
                var daily = Math.Round(rem / daysLeft, 2);
                var msg = $"Budget Approaching Limit ({usedPct:F1}%): {b.Department.DepartmentName} - {b.Account.AccountName}";
                await RaiseAsync(warnRule, msg, new
                {
                    scope = new { period = curr.PeriodName, account = b.Account.AccountCode, department = b.Department.DepartmentCode },
                    metrics = new { budget = b.BudgetAmount, actual, remaining = rem, allowedDailySpend = daily, usedPct },
                    suggestions = new[] { $"Essential spending only. Allowed average daily spend: ₱{daily:N2} ({daysLeft} days left)." }
                });
            }
        }

        // 3. Next-Quarter Predicted Overrun — one pass per configured threshold.
        var overrunRules = RulesOf(AlertRuleKind.PredictedOverrun);
        var nextPeriod = await _db.FiscalPeriods.Where(p => p.StartDate > asOfDate).OrderBy(p => p.StartDate).FirstOrDefaultAsync();
        if (nextPeriod is not null && overrunRules.Count > 0)
        {
            var nextBudgets = await _db.Budgets.Include(b => b.Account).Include(b => b.Department)
                .Where(b => b.PeriodID == nextPeriod.PeriodID && b.BudgetAmount > 0).ToListAsync();

            if (nextBudgets.Count == 0)
            {
                foreach (var overrunRule in overrunRules)
                {
                    await RaiseAsync(overrunRule, $"Next-Quarter Budget Missing ({nextPeriod.PeriodName}): Set department budgets.", new
                    {
                        scope = new { period = nextPeriod.PeriodName },
                        suggestions = new[] { $"Create budgets for {nextPeriod.PeriodName} to enable predicted overrun monitoring." }
                    });
                }
            }
            else
            {
                var hist = await _db.FiscalPeriods.Where(p => p.StartDate < nextPeriod.StartDate).OrderByDescending(p => p.StartDate).Take(4).ToListAsync();
                hist.Reverse();

                foreach (var nb in nextBudgets)
                {
                    var series = new List<decimal>();
                    foreach (var hp in hist)
                        series.Add(await GetActualSpendAsync(nb.AccountID, nb.DepartmentID, hp.StartDate, hp.EndDate));

                    var reg = ComputeLinearRegression(series);
                    // Fewer than two historical periods is not enough to project a
                    // trustworthy overrun; skip instead of alerting on a fake 0 value.
                    if (reg.InsufficientData)
                        continue;

                    var projPct = reg.Projection / nb.BudgetAmount * 100m;
                    foreach (var overrunRule in overrunRules)
                    {
                        if (projPct <= overrunRule.ThresholdValue)
                            continue;

                        var msg = $"Predicted Overrun ({nextPeriod.PeriodName}): {nb.Department.DepartmentName} - {nb.Account.AccountName} projected at {projPct:F1}% (R²={reg.RSquared?.ToString("F2") ?? "N/A"})";
                        await RaiseAsync(overrunRule, msg, new
                        {
                            scope = new { period = nextPeriod.PeriodName, account = nb.Account.AccountCode, department = nb.Department.DepartmentCode },
                            metrics = new { priorActual = series.LastOrDefault(), projected = reg.Projection, budget = nb.BudgetAmount, overrun = reg.Projection - nb.BudgetAmount, slope = reg.Slope, rSquared = reg.RSquared },
                            suggestions = new[] { "Raise next-quarter budget only if recurring drivers are justified; otherwise reduce recurring vendor spend." }
                        });
                    }
                }
            }
        }
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Updates the threshold percentage for a smart-engine alert rule.
    /// Restricted to administrators (SuperAdmin / FinanceManager) and audited.
    /// </summary>
    public async Task<AlertRule> UpdateAlertRuleThresholdAsync(
        int ruleId, decimal threshold, int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "ALERT_RULES", "update an alert rule threshold", ActorGuard.AlertAdminRoles);

        if (threshold < 0)
            throw DomainException.RuleViolation("Threshold value cannot be negative.");

        var rule = await _db.AlertRules.FirstOrDefaultAsync(r => r.RuleID == ruleId)
            ?? throw DomainException.NotFound("Alert rule not found.");

        var oldThreshold = rule.ThresholdValue;
        rule.ThresholdValue = threshold;

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "ALERT_RULES",
            EntityID = rule.RuleID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { Threshold = oldThreshold }),
            NewValues = JsonSerializer.Serialize(new
            {
                Threshold = rule.ThresholdValue,
                RuleCode = rule.RuleCode
            })
        });
        await _db.SaveChangesAsync();
        return rule;
    }

    /// <summary>
    /// Creates an additional alert rule/threshold. Multiple rules may share a
    /// kind (for example a 70% early warning next to the standard 80% warning);
    /// the background engine evaluates every active threshold.
    /// </summary>
    public async Task<AlertRule> CreateAlertRuleAsync(
        string code,
        string name,
        AlertRuleKind kind,
        decimal threshold,
        AlertSeverity severity,
        string targetRole,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "ALERT_RULES", "create an alert rule", ActorGuard.AlertAdminRoles);

        code = NormalizeRuleCode(code);
        name = (name ?? string.Empty).Trim();

        ValidateRule(name, threshold, severity, targetRole);
        if (kind == AlertRuleKind.Custom)
            throw DomainException.RuleViolation(
                "Choose a smart-engine metric (budget, cost surge or predicted overrun) for a new rule.");

        if (await _db.AlertRules.AnyAsync(r => r.RuleCode == code))
            throw DomainException.RuleViolation("An alert rule with that code already exists.");

        var rule = new AlertRule
        {
            RuleCode = code,
            RuleName = name,
            RuleKind = kind,
            ThresholdValue = threshold,
            Severity = severity,
            TargetRole = targetRole,
            Status = RecordStatus.Active
        };

        _db.AlertRules.Add(rule);
        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "ALERT_RULES",
            EntityID = rule.RuleID.ToString(),
            ActionType = AuditActionType.Insert,
            UserID = actorUserId,
            NewValues = RuleSnapshot(rule)
        });
        await _db.SaveChangesAsync();
        return rule;
    }

    /// <summary>
    /// Edits the operator-controlled fields of an alert rule. The code and
    /// metric kind stay stable so historical alerts keep their meaning.
    /// </summary>
    public async Task<AlertRule> UpdateAlertRuleAsync(
        int ruleId,
        string name,
        decimal threshold,
        AlertSeverity severity,
        string targetRole,
        RecordStatus status,
        int actorUserId)
    {
        await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "ALERT_RULES", "update an alert rule", ActorGuard.AlertAdminRoles);

        name = (name ?? string.Empty).Trim();
        ValidateRule(name, threshold, severity, targetRole);

        var rule = await _db.AlertRules.FirstOrDefaultAsync(r => r.RuleID == ruleId)
            ?? throw DomainException.NotFound("Alert rule not found.");

        var before = RuleSnapshot(rule);
        rule.RuleName = name;
        rule.ThresholdValue = threshold;
        rule.Severity = severity;
        rule.TargetRole = targetRole;
        rule.Status = status;

        await _db.SaveChangesAsync();

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "ALERT_RULES",
            EntityID = rule.RuleID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = before,
            NewValues = RuleSnapshot(rule)
        });
        await _db.SaveChangesAsync();
        return rule;
    }

    private static string NormalizeRuleCode(string? code)
    {
        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length == 0)
            throw DomainException.RuleViolation("Rule code is required.");
        if (normalized.Length > 64)
            throw DomainException.RuleViolation("Rule code must be 64 characters or less.");
        if (!normalized.All(c => char.IsLetterOrDigit(c) || c == '_') || !char.IsLetter(normalized[0]))
            throw DomainException.RuleViolation(
                "Rule code must start with a letter and contain only letters, digits or underscores.");
        return normalized;
    }

    private static void ValidateRule(
        string name, decimal threshold, AlertSeverity severity, string targetRole)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length < 3 || name.Length > 120)
            throw DomainException.RuleViolation("Rule name must be between 3 and 120 characters.");
        if (threshold < 0 || threshold > 1000)
            throw DomainException.RuleViolation("Threshold must be between 0 and 1000 percent.");
        if (!Enum.IsDefined(severity))
            throw DomainException.RuleViolation("Invalid alert severity.");
        if (!Enum.TryParse<UserRole>(targetRole, true, out _))
            throw DomainException.RuleViolation("Choose a valid role to receive the alert.");
    }

    private static string RuleSnapshot(AlertRule rule) => JsonSerializer.Serialize(new
    {
        rule.RuleCode,
        rule.RuleName,
        RuleKind = rule.RuleKind.ToString(),
        rule.ThresholdValue,
        Severity = rule.Severity.ToString(),
        rule.TargetRole,
        Status = rule.Status.ToString()
    });

    /// <summary>
    /// Marks a system alert as dismissed and records the change in the audit trail.
    /// A user may dismiss their own alerts; administrators may dismiss any alert.
    /// </summary>
    public async Task<SystemAlert> DismissAlertAsync(int alertId, int actorUserId)
    {
        var actor = await ActorGuard.EnsureAuthorizedAsync(
            _db, actorUserId, "SYSTEM_ALERTS", "dismiss an alert", ActorGuard.OperationalWriteRoles);

        var alert = await _db.SystemAlerts.FirstOrDefaultAsync(a => a.AlertID == alertId)
            ?? throw DomainException.NotFound("Alert not found.");

        if (alert.UserID != actor.UserID
            && actor.Role is not (UserRole.SuperAdmin or UserRole.FinanceManager))
        {
            throw DomainException.Forbidden("You can only dismiss your own alerts.");
        }

        var oldValue = alert.IsDismissed;
        alert.IsDismissed = "Yes";

        _db.AuditLogs.Add(new AuditLog
        {
            EntityName = "SYSTEM_ALERTS",
            EntityID = alert.AlertID.ToString(),
            ActionType = AuditActionType.Update,
            UserID = actorUserId,
            OldValues = JsonSerializer.Serialize(new { IsDismissed = oldValue }),
            NewValues = JsonSerializer.Serialize(new
            {
                IsDismissed = alert.IsDismissed,
                alert.RuleID,
                alert.Message
            })
        });
        await _db.SaveChangesAsync();
        return alert;
    }
}
