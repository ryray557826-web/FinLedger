using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class AlertRulesPage : ContentPage
{
    private readonly FinLedgerDbContext _db;

    public AlertRulesPage(FinLedgerDbContext db)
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
            var list = await _db.AlertRules.OrderBy(r => r.RuleID).ToListAsync();
            RulesList.ItemsSource = list;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load alert rules: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }
}
