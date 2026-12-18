using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Domain.Exceptions;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(ClaimId), "claimId")]
public partial class ExpenseClaimDetailsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly ExpenseBudgetService _expenseBudget;
    private string _claimId = "";
    private ExpenseClaim? _claim;

    public string ClaimId
    {
        get => _claimId;
        set
        {
            _claimId = value ?? "";
            if (int.TryParse(_claimId, out var id))
                _ = LoadAsync(id);
        }
    }

    public ExpenseClaimDetailsPage(
        FinLedgerDbContext db,
        AppSession session,
        ExpenseBudgetService expenseBudget)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _expenseBudget = expenseBudget;
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _claim = await _db.ExpenseClaims
                .Include(c => c.User)
                .Include(c => c.Approver)
                .Include(c => c.JournalEntry)
                .Include(c => c.Lines)
                .ThenInclude(l => l.Account)
                .FirstOrDefaultAsync(c => c.ClaimID == id);

            if (_claim == null)
            {
                ErrorLabel.Text = "Expense claim not found.";
                ErrorLabel.IsVisible = true;
                return;
            }

            var total = _claim.Lines.Sum(l => l.Amount);
            var claimant = _claim.User?.FullName ?? "-";
            var approver = _claim.Approver?.FullName ?? "-";
            var journal = _claim.JournalEntry?.EntryNumber ?? "-";

            HeaderLabel.Text =
                $"Claim: {_claim.ClaimNumber}\n" +
                $"Claimant: {claimant}\n" +
                $"Submitted: {_claim.SubmissionDate:yyyy-MM-dd}\n" +
                $"Status: {_claim.Status}\n" +
                $"Approver: {approver}\n" +
                $"Journal Entry: {journal}\n" +
                $"Lines: {_claim.Lines.Count} | Total: {total:N2}";

            LinesList.ItemsSource = _claim.Lines;
            ApprovalNotesEditor.Text = _claim.ApprovalNotes ?? "";
            DraftPanel.IsVisible = _claim.Status == ClaimStatus.Draft;
            ReviewPanel.IsVisible = _claim.Status == ClaimStatus.Submitted;
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load expense claim: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnSubmitClicked(object sender, EventArgs e)
    {
        if (_claim == null)
            return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var confirmed = await DisplayAlert(
            "Confirm Submission",
            $"Submit claim {_claim.ClaimNumber} for approval?",
            "Submit",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await _expenseBudget.SubmitClaimAsync(
                _claim.ClaimID, _session.CurrentUser.UserID);
            await DisplayAlert("Success", "Expense claim submitted.", "OK");
            await LoadAsync(_claim.ClaimID);
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to submit claim: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private async void OnApproveClicked(object sender, EventArgs e)
    {
        if (_claim == null)
            return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var confirmed = await DisplayAlert(
            "Approve Claim",
            "Approving this claim posts the expense to the ledger. Continue?",
            "Approve",
            "Cancel");
        if (!confirmed)
            return;

        var notes = string.IsNullOrWhiteSpace(ApprovalNotesEditor.Text)
            ? "Approved from MAUI claim review"
            : ApprovalNotesEditor.Text.Trim();

        try
        {
            var entry = await _expenseBudget.ApproveClaimAsync(
                _claim.ClaimID,
                _session.CurrentUser.UserID,
                DateOnly.FromDateTime(DateTime.Today),
                notes);

            await DisplayAlert(
                "Success",
                $"Expense claim approved and posted as {entry.EntryNumber}.",
                "OK");
            await LoadAsync(_claim.ClaimID);
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to approve claim: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private async void OnRejectClicked(object sender, EventArgs e)
    {
        if (_claim == null)
            return;
        if (_session.CurrentUser is not { Status: RecordStatus.Active })
        {
            await DisplayAlert("Error", "An active user session is required.", "OK");
            return;
        }

        var notes = ApprovalNotesEditor.Text?.Trim();
        if (string.IsNullOrWhiteSpace(notes))
        {
            ShowError("Enter rejection remarks before rejecting the claim.");
            return;
        }

        var confirmed = await DisplayAlert(
            "Reject Claim",
            $"Reject claim {_claim.ClaimNumber}?",
            "Reject",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await _expenseBudget.RejectClaimAsync(
                _claim.ClaimID, _session.CurrentUser.UserID, notes);
            await DisplayAlert("Success", "Expense claim rejected.", "OK");
            await LoadAsync(_claim.ClaimID);
        }
        catch (DomainException ex)
        {
            ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            ShowError($"Failed to reject claim: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//ExpenseClaimsPage");
    }
}
