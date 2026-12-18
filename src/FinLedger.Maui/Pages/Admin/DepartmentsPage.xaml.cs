using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class DepartmentsPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly DepartmentsService _departmentsService;
    private Department? _selected;

    public DepartmentsPage(
        FinLedgerDbContext db,
        AppSession session,
        DepartmentsService departmentsService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _departmentsService = departmentsService;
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
            var list = await _db.Departments.OrderBy(d => d.DepartmentCode).ToListAsync();
            DepartmentsList.ItemsSource = list;
            _selected = null;
            StatusLabel.Text = $"Total: {list.Count}";
        }
        catch (Exception ex)
        {
            StatusLabel.Text = "";
            await DisplayAlert("Error", $"Failed to load departments: {ex.Message}", "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e)
    {
        await LoadAsync();
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        await Shell.Current.GoToAsync("//NewDepartmentPage");
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as Department;
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a department to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditDepartmentPage?departmentId={_selected.DepartmentID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureActiveSessionAsync())
            return;

        if (_selected == null)
        {
            await DisplayAlert("No selection", "Please select a department to toggle status.", "OK");
            return;
        }

        var confirm = await DisplayAlert(
            "Confirm",
            $"Toggle status for '{_selected.DepartmentCode} - {_selected.DepartmentName}'?",
            "Yes",
            "No");
        if (!confirm)
            return;

        try
        {
            var updated = await _departmentsService.ToggleStatusAsync(
                _selected.DepartmentID,
                _session.CurrentUser!.UserID);

            await DisplayAlert("Success", $"Department status changed to {updated.Status}.", "OK");
            await LoadAsync();
        }
        catch (InvalidOperationException ex)
        {
            await DisplayAlert("Not allowed", ex.Message, "OK");
            await LoadAsync();
        }
        catch (DbUpdateException ex)
        {
            await DisplayAlert("Save failed", $"Database error: {ex.InnerException?.Message ?? ex.Message}", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", $"Unexpected error: {ex.Message}", "OK");
        }
    }

    private async Task<bool> EnsureActiveSessionAsync()
    {
        if (_session.CurrentUser is { Status: RecordStatus.Active })
            return true;

        await DisplayAlert("Sign in required", "An active user session is required to manage departments.", "OK");
        return false;
    }
}
