using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewFiscalPeriodPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly FiscalPeriodService _periodService;

    public NewFiscalPeriodPage(
        FinLedgerDbContext db,
        AppSession session,
        FiscalPeriodService periodService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _periodService = periodService;
        StartDatePicker.Date = DateTime.Today;
        EndDatePicker.Date = DateTime.Today.AddMonths(3);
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
            var fp = await _periodService.CreateAsync(name, start, end, actor.UserID);

            await DisplayAlert(
                "Success",
                $"Fiscal period '{fp.PeriodName}' created.",
                "OK");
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
