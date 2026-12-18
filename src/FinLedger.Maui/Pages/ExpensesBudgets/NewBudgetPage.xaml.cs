using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(BudgetId), "budgetId")]
[QueryProperty(nameof(PeriodId), "periodId")]
public partial class NewBudgetPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly BudgetService _budgetService;
    private List<FiscalPeriod> _periods = new();
    private List<Department> _departments = new();
    private List<ChartOfAccount> _accounts = new();
    private Budget? _budget;
    private string _budgetId = "";
    private string _periodId = "";
    private bool _loaded;

    public string BudgetId
    {
        get => _budgetId;
        set => _budgetId = value ?? "";
    }

    public string PeriodId
    {
        get => _periodId;
        set => _periodId = value ?? "";
    }

    public NewBudgetPage(
        FinLedgerDbContext db,
        AppSession session,
        BudgetService budgetService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _budgetService = budgetService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded)
            return;

        try
        {
            _loaded = true;
            await LoadLookupsAsync();
            await ApplyQueryStateAsync();
        }
        catch (Exception ex)
        {
            ShowError($"Failed to load budget data: {ex.Message}");
        }
    }

    private async Task LoadLookupsAsync()
    {
        _periods = await _db.FiscalPeriods
            .OrderBy(p => p.StartDate)
            .ToListAsync();
        _departments = await _db.Departments
            .Where(d => d.Status == RecordStatus.Active)
            .OrderBy(d => d.DepartmentName)
            .ToListAsync();
        _accounts = await _db.ChartOfAccounts
            .Where(a => a.AccountType == AccountType.Expense
                && a.Status == RecordStatus.Active)
            .OrderBy(a => a.AccountCode)
            .ToListAsync();

        PeriodPicker.ItemsSource = _periods.Select(p => p.PeriodName).ToList();
        DeptPicker.ItemsSource = _departments.Select(d => d.DepartmentName).ToList();
        AccountPicker.ItemsSource = _accounts
            .Select(a => $"{a.AccountCode} - {a.AccountName}")
            .ToList();
    }

    private async Task ApplyQueryStateAsync()
    {
        if (int.TryParse(BudgetId, out var budgetId) && budgetId > 0)
        {
            _budget = await _db.Budgets
                .FirstOrDefaultAsync(b => b.BudgetID == budgetId);

            if (_budget is null)
            {
                ShowError("Budget not found.");
                return;
            }

            Title = "Edit Budget";
            HeaderLabel.Text = "Edit Budget";
            SubtitleLabel.Text =
                "Update the allocation. Smart alerts are re-evaluated immediately.";
            SaveButton.Text = "Save Changes";

            PeriodPicker.SelectedIndex =
                _periods.FindIndex(p => p.PeriodID == _budget.PeriodID);
            DeptPicker.SelectedIndex =
                _departments.FindIndex(d => d.DepartmentID == _budget.DepartmentID);
            AccountPicker.SelectedIndex =
                _accounts.FindIndex(a => a.AccountID == _budget.AccountID);
            AmountEntry.Text = _budget.BudgetAmount.ToString("F2");
            return;
        }

        if (int.TryParse(PeriodId, out var periodId) && periodId > 0)
        {
            PeriodPicker.SelectedIndex =
                _periods.FindIndex(p => p.PeriodID == periodId);
        }
        else
        {
            var currentIndex = FiscalPeriodSelection.CurrentIndex(_periods);
            PeriodPicker.SelectedIndex = currentIndex >= 0
                ? currentIndex
                : (_periods.Count > 0 ? _periods.Count - 1 : -1);
        }

        AmountEntry.Text = "0";
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(
                PeriodPicker.SelectedIndex, "fiscal period", out var periodError))
        {
            ShowError(periodError);
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(
                DeptPicker.SelectedIndex, "department", out var departmentError))
        {
            ShowError(departmentError);
            return;
        }

        if (!MauiValidationHelper.ValidatePickerSelection(
                AccountPicker.SelectedIndex, "expense account", out var accountError))
        {
            ShowError(accountError);
            return;
        }

        if (!MauiValidationHelper.ValidateNonNegativeDecimal(
                AmountEntry.Text?.Trim(), "Budget Amount", out var amount, out var amountError))
        {
            ShowError(amountError);
            return;
        }

        var period = _periods[PeriodPicker.SelectedIndex];
        var department = _departments[DeptPicker.SelectedIndex];
        var account = _accounts[AccountPicker.SelectedIndex];

        var confirmed = await DisplayAlert(
            _budget is null ? "Set Budget" : "Update Budget",
            $"{(_budget is null ? "Set" : "Update")} {account.AccountCode} - {account.AccountName}\n" +
            $"Department: {department.DepartmentName}\n" +
            $"Period: {period.PeriodName}\n" +
            $"Amount: {amount:N2}",
            _budget is null ? "Create" : "Save",
            "Cancel");
        if (!confirmed)
            return;

        if (sender is Button button)
            button.IsEnabled = false;

        try
        {
            var saved = await _budgetService.SaveBudgetAsync(
                _budget?.BudgetID,
                period.PeriodID,
                department.DepartmentID,
                account.AccountID,
                amount,
                _session.CurrentUser.UserID);

            await DisplayAlert(
                "Success",
                $"Budget {(_budget is null ? "created" : "updated")} for " +
                $"{account.AccountCode} in {period.PeriodName} ({saved.BudgetAmount:N2}).",
                "OK");
            await Shell.Current.GoToAsync("//BudgetsPage");
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to save budget: {ex.InnerException?.Message ?? ex.Message}");
        }
        finally
        {
            if (sender is Button btn)
                btn.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private async void OnCancelClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//BudgetsPage");
    }
}
