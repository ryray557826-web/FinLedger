using FinLedger.Domain.Entities;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class JournalEntriesPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private JournalEntry? _selected;

    public JournalEntriesPage(FinLedgerDbContext db)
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
            var list = await _db.JournalEntries
                .OrderByDescending(j => j.JournalEntryID)
                .Take(100)
                .ToListAsync();
            EntriesList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Showing up to 100 (loaded: {list.Count})";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load journal entries: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//NewJournalEntryPage");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as JournalEntry;
    }

    private async void OnViewDetailsClicked(object sender, EventArgs e)
    {
        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a journal entry to view details.", "OK");
            return;
        }
        await Shell.Current.GoToAsync($"//JournalEntryDetailsPage?entryId={_selected.JournalEntryID}");
    }
}
