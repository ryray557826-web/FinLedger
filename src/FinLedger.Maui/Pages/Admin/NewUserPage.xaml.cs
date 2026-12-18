using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewUserPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly UsersAdminService _usersService;
    private List<Department> _departments = new();
    private UserRole[] _roles = Array.Empty<UserRole>();
    private bool _loaded;

    public NewUserPage(
        FinLedgerDbContext db,
        AppSession session,
        UsersAdminService usersService)
    {
        InitializeComponent();
        _db = db;
        _session = session;
        _usersService = usersService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_loaded)
            return;

        _loaded = true;
        try
        {
            _roles = Enum.GetValues<UserRole>();
            RolePicker.ItemsSource = _roles.Select(r => r.ToString()).ToList();
            RolePicker.SelectedIndex = Array.IndexOf(_roles, UserRole.OfficeClerk);

            _departments = await _db.Departments
                .Where(d => d.Status == RecordStatus.Active)
                .OrderBy(d => d.DepartmentName)
                .ToListAsync();

            var departmentNames = new List<string> { "(None)" };
            departmentNames.AddRange(_departments.Select(d => d.DepartmentName));
            DepartmentPicker.ItemsSource = departmentNames;
            DepartmentPicker.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            ShowError($"Failed to load user form: {ex.Message}");
        }
    }

    private bool CanManage =>
        _session.CurrentUser is { Status: RecordStatus.Active, Role: UserRole.SuperAdmin };

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (!CanManage)
        {
            ShowError("Only an active SuperAdmin can manage users.");
            return;
        }

        if (_session.CurrentUser is null)
        {
            ShowError("No user session.");
            return;
        }

        var userName = (UserNameEntry.Text ?? string.Empty).Trim();
        var fullName = (FullNameEntry.Text ?? string.Empty).Trim();
        var email = (EmailEntry.Text ?? string.Empty).Trim();
        var password = PasswordEntry.Text ?? string.Empty;

        if (string.IsNullOrWhiteSpace(userName))
        {
            ShowError("Username is required.");
            return;
        }
        if (userName.Length > 50)
        {
            ShowError("Username must be 50 characters or less.");
            return;
        }
        if (string.IsNullOrWhiteSpace(fullName))
        {
            ShowError("Full Name is required.");
            return;
        }
        if (fullName.Length > 100)
        {
            ShowError("Full Name must be 100 characters or less.");
            return;
        }
        if (email.Length > 100)
        {
            ShowError("Email must be 100 characters or less.");
            return;
        }
        if (password.Length < 6)
        {
            ShowError("Initial password must be at least 6 characters.");
            return;
        }
        if (RolePicker.SelectedIndex < 0 || RolePicker.SelectedIndex >= _roles.Length)
        {
            ShowError("Please select a role.");
            return;
        }

        var role = _roles[RolePicker.SelectedIndex];
        int? departmentId = DepartmentPicker.SelectedIndex > 0
            ? _departments[DepartmentPicker.SelectedIndex - 1].DepartmentID
            : null;

        CreateButton.IsEnabled = false;
        try
        {
            await _usersService.CreateAsync(
                userName,
                fullName,
                email,
                role,
                departmentId,
                password,
                _session.CurrentUser.UserID);

            await DisplayAlert("Success", $"User '{userName}' created.", "OK");
            await Shell.Current.GoToAsync("//UsersPage");
        }
        catch (InvalidOperationException ex)
        {
            ShowError(ex.Message);
        }
        catch (DbUpdateException ex)
        {
            ShowError($"Database error: {ex.InnerException?.Message ?? ex.Message}");
        }
        catch (Exception ex)
        {
            ShowError($"Unexpected error: {ex.Message}");
        }
        finally
        {
            CreateButton.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        await Shell.Current.GoToAsync("//UsersPage");
    }
}
