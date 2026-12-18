using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class FiscalPeriodsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly FiscalPeriodService _periodService;
    private FiscalPeriod? _selected;

    public FiscalPeriodsPage(
        FinLedgerDbContext db,
        AppSession session,
        FiscalPeriodService periodService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _periodService = periodService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ApplyAccessState();
        await LoadAsync();
    }

    private bool CanManage =>
        _session.CurrentUser is { Status: RecordStatus.Active, Role: UserRole.SuperAdmin };

    private void ApplyAccessState()
    {
        NewButton.IsEnabled = CanManage;
        EditButton.IsEnabled = CanManage;
        ToggleButton.IsEnabled = CanManage;
        AccessNoticeLabel.IsVisible = !CanManage;
    }

    private async Task LoadAsync()
    {
        try
        {
            var list = await _db.FiscalPeriods.OrderBy(p => p.StartDate).ToListAsync();
            PeriodsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load fiscal periods: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        await Shell.Current.GoToAsync("//NewFiscalPeriodPage");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as FiscalPeriod;
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a fiscal period to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditFiscalPeriodPage?periodId={_selected.PeriodID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a fiscal period.", "OK");
            return;
        }

        if (_session.CurrentUser is null)
        {
            await DisplayAlert("Error", "No user session.", "OK");
            return;
        }

        var target = _selected.Status == FiscalPeriodStatus.Open
            ? FiscalPeriodStatus.Locked
            : FiscalPeriodStatus.Open;

        var confirm = await DisplayAlert(
            "Confirm",
            $"Set '{_selected.PeriodName}' to {target}?",
            "Yes",
            "No");
        if (!confirm)
            return;

        try
        {
            var updated = await _periodService.ToggleLockAsync(
                _selected.PeriodID, _session.CurrentUser.UserID);

            await DisplayAlert("Success", $"Period set to {updated.Status}.", "OK");
            await LoadAsync();
        }
        catch (InvalidOperationException ex)
        {
            await DisplayAlert("Not allowed", ex.Message, "OK");
            await LoadAsync();
        }
        catch (DbUpdateException ex)
        {
            await DisplayAlert("Save failed", $"Database error: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Unexpected error: {ex.Message}", "OK");
        }
    }

    private async Task<bool> EnsureCanManageAsync()
    {
        if (CanManage)
            return true;

        await DisplayAlert(
            "Read-only",
            "Only an active SuperAdmin can manage fiscal periods.",
            "OK");
        return false;
    }
}
