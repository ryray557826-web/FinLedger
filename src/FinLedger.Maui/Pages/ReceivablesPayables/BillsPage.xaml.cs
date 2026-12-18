using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class BillsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private Bill? _selected;

    public BillsPage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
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
            var list = await _db.Bills
                .Include(b => b.Vendor)
                .OrderByDescending(b => b.BillID)
                .Take(100)
                .ToListAsync();
            BillsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Showing up to 100 (loaded: {list.Count})";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load bills: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as Bill;
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//NewBillPage");
    }

    private async void OnViewDetailsClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a bill to view details.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//BillDetailsPage?billId={_selected.BillID}");
    }

    private async void OnEditDraftClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a bill to edit.", "OK");
            return;
        }
        if (_selected.Status != DocumentStatus.Draft)
        {
            await DisplayAlert("Invalid", "Only Draft bills can be edited.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//EditDraftBillPage?billId={_selected.BillID}");
    }

    private async void OnPostClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a bill to post.", "OK");
            return;
        }
        if (_selected.Status != DocumentStatus.Draft)
        {
            await DisplayAlert("Invalid", "Only Draft bills can be posted.", "OK");
            return;
        }
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }
        try
        {
            await _receivablesPayables.PostBillAsync(_selected.BillID, _session.CurrentUser.UserID);
            await DisplayAlert("Success", "Bill posted.", "OK");
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to post bill: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
    }
}
