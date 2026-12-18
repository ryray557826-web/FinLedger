using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewBillPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ReceivablesPayablesService _receivablesPayables;
    private List<Vendor> _vendors = new();

    public NewBillPage(
        FinLedgerDbContext db,
        AppSession session,
        ReceivablesPayablesService receivablesPayables)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _receivablesPayables = receivablesPayables;
        BillDatePicker.Date = DateTime.Today;
        DueDatePicker.Date = DateTime.Today.AddDays(30);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            _vendors = await _db.Vendors.Where(v => v.Status == RecordStatus.Active).OrderBy(v => v.VendorCode).ToListAsync();
            VendorPicker.ItemsSource = _vendors.Select(v => $"{v.VendorCode} - {v.VendorName}").ToList();
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load vendors: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create a bill.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (sender is Button btn) btn.IsEnabled = false;
        try
        {
            if (VendorPicker.SelectedIndex < 0 || _vendors.Count == 0)
            {
                ErrorLabel.Text = "Please select a vendor.";
                ErrorLabel.IsVisible = true;
                return;
            }
            var billDt = BillDatePicker.Date ?? DateTime.Today;
            var dueDt = DueDatePicker.Date ?? DateTime.Today;
            var billDate = DateOnly.FromDateTime(billDt);
            var due = DateOnly.FromDateTime(dueDt);
            if (due < billDate)
            {
                ErrorLabel.Text = "Due Date must be on or after Bill Date.";
                ErrorLabel.IsVisible = true;
                return;
            }
            var vendor = _vendors[VendorPicker.SelectedIndex];
            var bill = await _receivablesPayables.CreateDraftBillAsync(
                vendor.VendorID, billDate, due, actor.UserID);

            await DisplayAlert("Success", $"Draft bill {bill.BillNumber} created.", "OK");
            await Shell.Current.GoToAsync("//BillsPage");
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to create bill: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            if (sender is Button btn2) btn2.IsEnabled = true;
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//BillsPage");
    }
}
