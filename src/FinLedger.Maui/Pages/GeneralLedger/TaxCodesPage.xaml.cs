using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class TaxCodesPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly TaxCodesService _taxCodesService;
    private TaxCode? _selected;

    public TaxCodesPage(
        FinLedgerDbContext db,
        AppSession session,
        TaxCodesService taxCodesService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _taxCodesService = taxCodesService;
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
            var list = await _db.TaxCodes.OrderBy(t => t.Code).ToListAsync();
            TaxCodesList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load tax codes: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        await Shell.Current.GoToAsync("//NewTaxCodePage");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as TaxCode;
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a tax code to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditTaxCodePage?taxId={_selected.TaxID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a tax code to toggle status.", "OK");
            return;
        }

        var confirm = await DisplayAlert("Confirm", $"Toggle status for '{_selected.Code}'?", "Yes", "No");
        if (!confirm)
            return;

        try
        {
            var updated = await _taxCodesService.ToggleStatusAsync(
                _selected.TaxID,
                _session.CurrentUser!.UserID);

            await DisplayAlert("Success", $"Tax code status changed to {updated.Status}.", "OK");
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

        await DisplayAlert("Sign in required", "An active user session is required to manage tax codes.", "OK");
        return false;
    }
}
