using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class ExpenseClaimsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private ClaimListItem? _selected;

    public ExpenseClaimsPage(FinLedgerDbContext db)
    {
        InitializeComponent();
        _db = db;
    }

    private sealed class ClaimListItem
    {
        public int ClaimID { get; init; }
        public string ClaimNumber { get; init; } = "";
        public string ClaimantName { get; init; } = "";
        public DateOnly SubmissionDate { get; init; }
        public ClaimStatus Status { get; init; }
        public decimal Total { get; init; }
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
            var list = await _db.ExpenseClaims
                .Include(c => c.User)
                .Include(c => c.Lines)
                .OrderByDescending(c => c.ClaimID)
                .Take(100)
                .Select(c => new ClaimListItem
                {
                    ClaimID = c.ClaimID,
                    ClaimNumber = c.ClaimNumber,
                    ClaimantName = c.User.FullName,
                    SubmissionDate = c.SubmissionDate,
                    Status = c.Status,
                    Total = c.Lines.Sum(l => l.Amount)
                })
                .ToListAsync();

            ClaimsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Showing up to 100 (loaded: {list.Count})";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load expense claims: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as ClaimListItem;
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//NewExpenseClaimPage");
    }

    private async void OnViewDetailsClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a claim to view details.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//ExpenseClaimDetailsPage?claimId={_selected.ClaimID}");
    }
}
