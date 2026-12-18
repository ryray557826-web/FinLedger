using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class InvoicesPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private Invoice? _selected;

    public InvoicesPage(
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
            var list = await _db.Invoices
                .Include(i => i.Customer)
                .OrderByDescending(i => i.InvoiceID)
                .Take(100)
                .ToListAsync();
            InvoicesList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Showing up to 100 (loaded: {list.Count})";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load invoices: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as Invoice;
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//NewInvoicePage");
    }

    private async void OnViewDetailsClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select an invoice to view details.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//InvoiceDetailsPage?invoiceId={_selected.InvoiceID}");
    }

    private async void OnEditDraftClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select an invoice to edit.", "OK");
            return;
        }
        if (_selected.Status != DocumentStatus.Draft)
        {
            await DisplayAlert("Invalid", "Only Draft invoices can be edited.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//EditDraftInvoicePage?invoiceId={_selected.InvoiceID}");
    }

    private async void OnPostClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select an invoice to post.", "OK");
            return;
        }
        if (_selected.Status != DocumentStatus.Draft)
        {
            await DisplayAlert("Invalid", "Only Draft invoices can be posted.", "OK");
            return;
        }
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }
        try
        {
            await _receivablesPayables.PostInvoiceAsync(_selected.InvoiceID, _session.CurrentUser.UserID);
            await DisplayAlert("Success", "Invoice posted.", "OK");
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Failed to post invoice: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
    }
}
