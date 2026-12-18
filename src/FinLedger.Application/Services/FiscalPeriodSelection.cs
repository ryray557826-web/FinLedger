using FinLedger.Domain.Entities;

namespace FinLedger.Application.Services;

/// <summary>
/// Resolves fiscal periods relative to a point in time so callers never have
/// to hard-code a period name or calendar year.
/// </summary>
public static class FiscalPeriodSelection
{
    /// <summary>
    /// Returns the period containing <paramref name="asOf"/>. When no period
    /// covers that date, returns the most recent period that started on or
    /// before it, and finally the earliest configured period.
    /// </summary>
    public static FiscalPeriod? Current(
        IReadOnlyList<FiscalPeriod> periods,
        DateOnly? asOf = null)
    {
        if (periods.Count == 0)
            return null;

        var date = asOf ?? DateOnly.FromDateTime(DateTime.Today);

        var containing = periods.FirstOrDefault(p => p.StartDate <= date && p.EndDate >= date);
        if (containing is not null)
            return containing;

        var preceding = periods
            .Where(p => p.StartDate <= date)
            .OrderByDescending(p => p.StartDate)
            .FirstOrDefault();
        if (preceding is not null)
            return preceding;

        return periods.OrderBy(p => p.StartDate).First();
    }

    /// <summary>Index of the current period in a list ordered by start date.</summary>
    public static int CurrentIndex(IReadOnlyList<FiscalPeriod> periods, DateOnly? asOf = null)
    {
        var current = Current(periods, asOf);
        return current is null ? -1 : IndexOf(periods, current.PeriodID);
    }

    /// <summary>
    /// Returns the first period starting after the current period ends, i.e.
    /// the next planning/projection target.
    /// </summary>
    public static FiscalPeriod? Next(
        IReadOnlyList<FiscalPeriod> periods,
        FiscalPeriod? current = null)
    {
        current ??= Current(periods);
        if (current is null)
            return null;

        return periods
            .Where(p => p.StartDate > current.EndDate)
            .OrderBy(p => p.StartDate)
            .FirstOrDefault();
    }

    /// <summary>Returns the period immediately preceding the supplied period.</summary>
    public static FiscalPeriod? Previous(
        IReadOnlyList<FiscalPeriod> periods,
        FiscalPeriod? current = null)
    {
        current ??= Current(periods);
        if (current is null)
            return null;

        return periods
            .Where(p => p.EndDate < current.StartDate)
            .OrderByDescending(p => p.EndDate)
            .FirstOrDefault();
    }

    /// <summary>
    /// Returns up to <paramref name="count"/> periods ending with the current
    /// (or supplied) period, ordered by start date. Useful for trend charts.
    /// </summary>
    public static List<FiscalPeriod> Recent(
        IReadOnlyList<FiscalPeriod> periods,
        int count,
        FiscalPeriod? endingWith = null)
    {
        endingWith ??= Current(periods);
        if (endingWith is null)
            return new List<FiscalPeriod>();

        return periods
            .Where(p => p.StartDate <= endingWith.EndDate)
            .OrderByDescending(p => p.StartDate)
            .Take(count)
            .OrderBy(p => p.StartDate)
            .ToList();
    }

    public static int IndexOf(IReadOnlyList<FiscalPeriod> periods, int periodId)
    {
        for (var i = 0; i < periods.Count; i++)
        {
            if (periods[i].PeriodID == periodId)
                return i;
        }

        return -1;
    }
}
