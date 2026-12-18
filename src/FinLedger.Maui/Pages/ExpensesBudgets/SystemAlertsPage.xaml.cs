using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class SystemAlertsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly SmartEngineService _smart;
    private SystemAlert? _selected;

    public SystemAlertsPage(
        FinLedgerDbContext db,
        AppSession session,
        SmartEngineService smart)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _smart = smart;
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
            if (_session.CurrentUser is null)
            {
                StatusLabel.Text = "No user session.";
                AlertsList.ItemsSource = null;
                return;
            }

            var list = await _db.SystemAlerts
                .Include(a => a.Rule)
                .Where(a => a.UserID == _session.CurrentUser.UserID)
                .OrderByDescending(a => a.AlertID)
                .Take(200)
                .ToListAsync();

            AlertsList.ItemsSource = list;
            _selected = null;

            var open = list.Count(a => a.IsDismissed != "Yes");
            StatusLabel.Text = $"Loaded: {list.Count} | Open: {open}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load alerts: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as SystemAlert;
    }

    private async void OnRunSmartEngineClicked(object sender, EventArgs e)
    {
        if (_session.CurrentUser is null)
        {
            await DisplayAlert("Error", "No user session.", "OK");
            return;
        }

        try
        {
            var openBefore = await _db.SystemAlerts.CountAsync(a =>
                a.UserID == _session.CurrentUser.UserID && a.IsDismissed != "Yes");

            await _smart.EvaluateForDateAsync(DateOnly.FromDateTime(DateTime.Today));

            var openAfter = await _db.SystemAlerts.CountAsync(a =>
                a.UserID == _session.CurrentUser.UserID && a.IsDismissed != "Yes");

            await LoadAsync();

            var created = Math.Max(0, openAfter - openBefore);
            await DisplayAlert(
                "Smart Engine",
                created == 0
                    ? "Evaluation complete. No new alerts were raised."
                    : $"Evaluation complete. {created} new alert(s) raised.",
                "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Smart Engine",
                $"Failed to evaluate alerts: {ex.InnerException?.Message ?? ex.Message}",
                "OK");
        }
    }

    private async void OnDismissClicked(object sender, EventArgs e)
    {
        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            await DisplayAlert("Sign in required", "An active user session is required to dismiss alerts.", "OK");
            return;
        }

        if (_selected is null)
        {
            await DisplayAlert("No selection", "Please select an alert to dismiss.", "OK");
            return;
        }

        if (_selected.IsDismissed == "Yes")
        {
            await DisplayAlert("Info", "Alert is already dismissed.", "OK");
            return;
        }

        try
        {
            await _smart.DismissAlertAsync(_selected.AlertID, actor.UserID);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Error",
                $"Failed to dismiss alert: {ex.InnerException?.Message ?? ex.Message}",
                "OK");
        }
    }
}
