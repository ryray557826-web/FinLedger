using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class ProjectionsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly SmartEngineService _smart;
    private List<FiscalPeriod> _periods = new();
    private List<IReadOnlyList<object?>> _exportRows = new();
    private string _exportPeriodName = "";

    public ProjectionsPage(FinLedgerDbContext db, SmartEngineService smart)
    {
        InitializeComponent();
        _db = db;
        _smart = smart;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            _periods = await _db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
            PeriodPicker.ItemsSource = _periods.Select(p => p.PeriodName).ToList();
            var target = FiscalPeriodSelection.Next(_periods);
            var idx = target is null ? -1 : FiscalPeriodSelection.IndexOf(_periods, target.PeriodID);
            PeriodPicker.SelectedIndex = idx >= 0
                ? idx
                : (_periods.Count > 0 ? _periods.Count - 1 : -1);
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load periods: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private sealed class RowItem
    {
        public string Title { get; init; } = "";
        public string Details { get; init; } = "";
        public string Status { get; init; } = "";
    }

    private async void OnLoadClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        StatusLabel.Text = "";
        RowsList.ItemsSource = null;
        _exportRows = new List<IReadOnlyList<object?>>();

        if (PeriodPicker.SelectedIndex < 0 || _periods.Count == 0)
        {
            ErrorLabel.Text = "Please select a target fiscal period.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            var target = _periods[PeriodPicker.SelectedIndex];
            var budgets = await _db.Budgets
                .Include(b => b.Department)
                .Include(b => b.Account)
                .Where(b => b.PeriodID == target.PeriodID && b.BudgetAmount > 0)
                .OrderBy(b => b.Department.DepartmentName)
                .ThenBy(b => b.Account.AccountCode)
                .ToListAsync();

            if (budgets.Count == 0)
            {
                ErrorLabel.Text =
                    $"No budgets are configured for {target.PeriodName}. Set budgets first.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var history = await _db.FiscalPeriods
                .Where(p => p.StartDate < target.StartDate)
                .OrderByDescending(p => p.StartDate)
                .Take(4)
                .ToListAsync();
            history.Reverse();

            if (history.Count == 0)
            {
                ErrorLabel.Text =
                    $"No prior fiscal periods exist before {target.PeriodName} for regression history.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var rows = new List<RowItem>();
            int overruns = 0;

            foreach (var budget in budgets)
            {
                var series = new List<decimal>();
                foreach (var period in history)
                {
                    series.Add(await _smart.GetActualSpendAsync(
                        budget.AccountID,
                        budget.DepartmentID,
                        period.StartDate,
                        period.EndDate));
                }

                var regression = SmartEngineService.ComputeLinearRegression(series);
                var projectedPct = Math.Round(regression.Projection / budget.BudgetAmount * 100m, 1);
                var variance = regression.Projection - budget.BudgetAmount;
                var status = projectedPct > 100m ? "Predicted Overrun" : "Within Budget";
                if (projectedPct > 100m) overruns++;

                var confidence = regression.RSquared is null
                    ? "Low (insufficient history)"
                    : regression.LowConfidence
                        ? $"Low (R\u00b2={regression.RSquared.Value:F2})"
                        : $"Good (R\u00b2={regression.RSquared.Value:F2})";

                rows.Add(new RowItem
                {
                    Title = $"{budget.Department.DepartmentName} - " +
                            $"{budget.Account.AccountCode} {budget.Account.AccountName}",
                    Details = $"Projected: {regression.Projection:N2} | " +
                              $"Budget: {budget.BudgetAmount:N2} | " +
                              $"Variance: {variance:N2} | " +
                              $"Projected usage: {projectedPct:F1}% | {confidence}",
                    Status = status
                });

                _exportRows.Add(new object?[]
                {
                    target.PeriodName,
                    budget.Department.DepartmentName,
                    budget.Account.AccountCode,
                    budget.Account.AccountName,
                    regression.Slope,
                    regression.Projection,
                    budget.BudgetAmount,
                    projectedPct,
                    regression.RSquared,
                    confidence,
                    status
                });
            }

            RowsList.ItemsSource = rows;
            _exportPeriodName = target.PeriodName;
            StatusLabel.Text =
                $"{target.PeriodName}: {rows.Count} projection(s) from {history.Count} historical period(s) | " +
                $"Predicted overruns: {overruns}";
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to build projections: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnExportClicked(object sender, EventArgs e)
    {
        if (_exportRows.Count == 0)
        {
            await DisplayAlert("Export", "Load the projections before exporting.", "OK");
            return;
        }

        try
        {
            var headers = new[]
            {
                "TargetPeriod", "Department", "AccountCode", "AccountName",
                "Slope", "Projected", "Budget", "ProjectedPercent",
                "RSquared", "Confidence", "Status"
            };

            var safePeriod = string.Concat(_exportPeriodName.Select(c =>
                char.IsLetterOrDigit(c) ? c : '_'));
            await ReportExportHelper.ExportCsvAsync(
                $"Projections_{safePeriod}",
                headers,
                _exportRows,
                $"Projections {_exportPeriodName}");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Export failed", ex.Message, "OK");
        }
    }
}
