using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(PeriodId), "periodId")]
public partial class EditFiscalPeriodPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly FiscalPeriodService _periodService;
    private FiscalPeriod? _period;
    private string _periodId = "";

    public string PeriodId
    {
        get => _periodId;
        set
        {
            _periodId = value ?? "";
            if (int.TryParse(_periodId, out var id))
                _ = LoadAsync(id);
        }
    }

    public EditFiscalPeriodPage(
        FinLedgerDbContext db,
        AppSession session,
        FiscalPeriodService periodService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _periodService = periodService;
    }

    private async Task LoadAsync(int id)
    {
        try
        {
            _period = await _db.FiscalPeriods.FirstOrDefaultAsync(p => p.PeriodID == id);
            if (_period == null)
            {
                ErrorLabel.Text = "Fiscal period not found.";
                ErrorLabel.IsVisible = true;
                return;
            }
            NameEntry.Text = _period.PeriodName;
            StartDatePicker.Date = _period.StartDate.ToDateTime(TimeOnly.MinValue);
            EndDatePicker.Date = _period.EndDate.ToDateTime(TimeOnly.MinValue);
            StatusInfoLabel.Text = $"Status: {_period.Status}";
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load period: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active, Role: UserRole.SuperAdmin } actor)
        {
            ErrorLabel.Text = "Only an active SuperAdmin can manage fiscal periods.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_period == null)
        {
            ErrorLabel.Text = "No period loaded.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_period.Status == FiscalPeriodStatus.Locked)
        {
            ErrorLabel.Text = "Locked fiscal periods cannot be edited. Re-open the period first.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var name = (NameEntry.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Period Name is required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (name.Length > 50)
        {
            ErrorLabel.Text = "Period Name must be 50 characters or less.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var startDt = StartDatePicker.Date ?? DateTime.Today;
        var endDt = EndDatePicker.Date ?? DateTime.Today;
        var start = DateOnly.FromDateTime(startDt);
        var end = DateOnly.FromDateTime(endDt);
        if (start >= end)
        {
            ErrorLabel.Text = "Start Date must be earlier than End Date.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            await _periodService.UpdateAsync(
                _period.PeriodID,
                name,
                start,
                end,
                actor.UserID);

            await DisplayAlert("Success", "Fiscal period updated.", "OK");
            await Shell.Current.GoToAsync("//FiscalPeriodsPage");
        }
        catch (InvalidOperationException ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        catch (DbUpdateException ex)
        {
            ErrorLabel.Text = $"Database error: {ex.InnerException?.Message ?? ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Unexpected error: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//FiscalPeriodsPage");
    }
}
