using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class PaymentsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;

    public PaymentsPage(FinLedgerDbContext db)
    {
        InitializeComponent();
        _db = db;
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
            var list = await _db.Payments
                .Include(p => p.Invoice)
                .Include(p => p.Bill)
                .OrderByDescending(p => p.PaymentID)
                .Take(200)
                .ToListAsync();
            PaymentsList.ItemsSource = list;
            StatusLabel.Text = $"Loaded: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load payments: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnRecordCollectionClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//RecordPaymentPage?mode=collection");
    }

    private async void OnRecordDisbursementClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//RecordPaymentPage?mode=disbursement");
    }
}
