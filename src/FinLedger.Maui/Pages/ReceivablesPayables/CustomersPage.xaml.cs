using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class CustomersPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly CustomersService _customersService;
    private Customer? _selected;

    public CustomersPage(
        FinLedgerDbContext db,
        AppSession session,
        CustomersService customersService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _customersService = customersService;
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
            var list = await _db.Customers.OrderBy(c => c.CustomerCode).ToListAsync();
            CustomersList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load customers: {ex.Message}", "OK");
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

        await Shell.Current.GoToAsync("//NewCustomerPage");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as Customer;
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a customer to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditCustomerPage?customerId={_selected.CustomerID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a customer to toggle status.", "OK");
            return;
        }

        var confirm = await DisplayAlert("Confirm", $"Toggle status for '{_selected.CustomerCode}'?", "Yes", "No");
        if (!confirm)
            return;

        try
        {
            var updated = await _customersService.ToggleStatusAsync(
                _selected.CustomerID,
                _session.CurrentUser!.UserID);

            await DisplayAlert("Success", $"Customer status changed to {updated.Status}.", "OK");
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

        await DisplayAlert("Sign in required", "An active user session is required to manage customers.", "OK");
        return false;
    }
}
