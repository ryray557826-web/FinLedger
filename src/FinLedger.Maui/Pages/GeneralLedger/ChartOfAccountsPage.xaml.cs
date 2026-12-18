using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class ChartOfAccountsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ChartOfAccountsService _accountsService;
    private ChartOfAccount? _selected;

    public ChartOfAccountsPage(
        FinLedgerDbContext db,
        AppSession session,
        ChartOfAccountsService accountsService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _accountsService = accountsService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var list = await _db.ChartOfAccounts.OrderBy(a => a.AccountCode).ToListAsync();
            AccountsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load accounts: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as ChartOfAccount;
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        await Shell.Current.GoToAsync("//NewAccountPage");
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select an account to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditAccountPage?accountId={_selected.AccountID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select an account to toggle status.", "OK");
            return;
        }

        var confirm = await DisplayAlert("Confirm", $"Toggle status for '{_selected.AccountCode}'?", "Yes", "No");
        if (!confirm)
            return;

        try
        {
            var updated = await _accountsService.ToggleStatusAsync(
                _selected.AccountID,
                _session.CurrentUser!.UserID);

            await DisplayAlert("Success", $"Account status changed to {updated.Status}.", "OK");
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

    private async Task<bool> EnsureActiveSessionAsync()
    {
        if (_session.CurrentUser is { Status: RecordStatus.Active })
            return true;

        await DisplayAlert("Sign in required", "An active user session is required to manage the chart of accounts.", "OK");
        return false;
    }
}
