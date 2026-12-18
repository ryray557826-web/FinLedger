using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(DepartmentId), "departmentId")]
public partial class EditDepartmentPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly DepartmentsService _departmentsService;
    private Department? _department;
    private string _departmentId = "";
    private bool _loadingDepartment;

    public string DepartmentId
    {
        get => _departmentId;
        set
        {
            _departmentId = value ?? "";
            if (int.TryParse(_departmentId, out var id))
                _ = LoadDepartmentAsync(id);
        }
    }

    public EditDepartmentPage(
        FinLedgerDbContext db,
        AppSession session,
        DepartmentsService departmentsService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _departmentsService = departmentsService;
    }

    private async Task LoadDepartmentAsync(int id)
    {
        if (_loadingDepartment)
            return;

        _loadingDepartment = true;
        try
        {
            _department = await _db.Departments.FirstOrDefaultAsync(d => d.DepartmentID == id);
            if (_department == null)
            {
                ErrorLabel.Text = "Department not found.";
                ErrorLabel.IsVisible = true;
                CodeEntry.IsEnabled = false;
                NameEntry.IsEnabled = false;
                return;
            }
            CodeEntry.Text = _department.DepartmentCode;
            NameEntry.Text = _department.DepartmentName;
            StatusInfoLabel.Text = $"Status: {_department.Status}";
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = $"Failed to load department: {ex.Message}";
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            _loadingDepartment = false;
        }
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to update a department.";
            ErrorLabel.IsVisible = true;
            return;
        }

        if (_department == null)
        {
            ErrorLabel.Text = "No department loaded.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var code = (CodeEntry.Text ?? "").Trim();
        var name = (NameEntry.Text ?? "").Trim();

        if (string.IsNullOrWhiteSpace(code))
        {
            ErrorLabel.Text = "Department Code is required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Department Name is required.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (code.Length > 50)
        {
            ErrorLabel.Text = "Department Code must be 50 characters or less.";
            ErrorLabel.IsVisible = true;
            return;
        }
        if (name.Length > 100)
        {
            ErrorLabel.Text = "Department Name must be 100 characters or less.";
            ErrorLabel.IsVisible = true;
            return;
        }

        try
        {
            await _departmentsService.UpdateAsync(
                _department.DepartmentID,
                code,
                name,
                actor.UserID);

            await DisplayAlert("Success", "Department updated.", "OK");
            await Shell.Current.GoToAsync("//DepartmentsPage");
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
        await Shell.Current.GoToAsync("//DepartmentsPage");
    }
}
