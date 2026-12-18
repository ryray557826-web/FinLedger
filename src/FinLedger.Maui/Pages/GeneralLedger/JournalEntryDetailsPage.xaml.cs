using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(EntryId), "entryId")]
public partial class JournalEntryDetailsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly PostingService _posting;
    private string _entryId = "";
    private JournalEntry? _entry;

    public string EntryId
    {
        get => _entryId;
        set
        {
            _entryId = value ?? "";
            if (int.TryParse(_entryId, out var id))
                _ = LoadAsync(id);
        }
    }

    public JournalEntryDetailsPage(
        FinLedgerDbContext db,
        AppSession session,
        PostingService posting)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _posting = posting;
        ReversalDatePicker.Date = DateTime.Today;
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _entry = await _db.JournalEntries
                .Include(j => j.Lines)
                .ThenInclude(l => l.Account)
                .Include(j => j.ReversesEntry)
                .FirstOrDefaultAsync(j => j.JournalEntryID == id);

            if (_entry == null)
            {
                ErrorLabel.Text = "Journal entry not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var debit = _entry.Lines.Sum(l => l.Debit);
            var credit = _entry.Lines.Sum(l => l.Credit);
            var balanced = debit == credit && debit > 0;
            var reversalOf = _entry.ReversesEntry?.EntryNumber ?? "-";
            var alreadyReversed = await _db.JournalEntries.AnyAsync(
                j => j.ReversesEntryID == _entry.JournalEntryID
                    && j.Status == EntryStatus.Posted);

            HeaderLabel.Text =
                $"Entry: {_entry.EntryNumber}\n" +
                $"Date: {_entry.PostingDate:yyyy-MM-dd}\n" +
                $"Description: {_entry.Description}\n" +
                $"Status: {_entry.Status}\n" +
                $"Reversal Of: {reversalOf}\n" +
                $"Debit: {debit:N2} | Credit: {credit:N2} | {(balanced ? "Balanced" : "Not balanced")}";

            LinesList.ItemsSource = _entry.Lines;
            ReversalPanel.IsVisible = _entry.Status == EntryStatus.Posted
                && _entry.ReversesEntryID == null
                && !alreadyReversed;
            ReversalDatePicker.Date = DateTime.Today;
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load journal entry: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnReverseClicked(object sender, EventArgs e)
    {
        if (_entry == null)
            return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var reversalDate = DateOnly.FromDateTime(
            ReversalDatePicker.Date ?? DateTime.Today);
        var reason = string.IsNullOrWhiteSpace(ReasonEntry.Text)
            ? null
            : ReasonEntry.Text.Trim();

        var confirmed = await DisplayAlert(
            "Confirm Reversal",
            $"Post a reversal of {_entry.EntryNumber} on {reversalDate:yyyy-MM-dd}?",
            "Reverse",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            var (reversal, _) = await _posting.ReverseEntryAsync(
                _entry.JournalEntryID,
                reversalDate,
                _session.CurrentUser.UserID,
                reason);

            await DisplayAlert(
                "Success",
                $"Reversal {reversal.EntryNumber} posted.",
                "OK");
            await LoadAsync(_entry.JournalEntryID);
        }
        catch (DomainException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to reverse entry: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//JournalEntriesPage");
    }
}
