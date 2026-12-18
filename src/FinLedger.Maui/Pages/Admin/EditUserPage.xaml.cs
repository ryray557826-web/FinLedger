using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

[QueryProperty(nameof(UserId), "userId")]
public partial class EditUserPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly UsersAdminService _usersService;
    private List<Department> _departments = new();
    private UserRole[] _roles = Array.Empty<UserRole>();
    private User? _user;
    private string _userId = "";
    private bool _lookupsLoaded;
    private bool _loadingUser;

    public string UserId
    {
        get => _userId;
        set
        {
            _userId = value ?? string.Empty;
            if (_lookupsLoaded && int.TryParse(_userId, out var id))
                _ = LoadUserAsync(id);
        }
    }

    public EditUserPage(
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
        if (!_lookupsLoaded)
        {
            _lookupsLoaded = true;
            await LoadLookupsAsync();
        }

        if (_user is null
            && !_loadingUser
            && int.TryParse(UserId, out var id))
        {
            await LoadUserAsync(id);
        }
    }

    private async Task LoadLookupsAsync()
    {
        try
        {
            _roles = Enum.GetValues<UserRole>();
            RolePicker.ItemsSource = _roles.Select(r => r.ToString()).ToList();

            _departments = await _db.Departments
                .Where(d => d.Status == RecordStatus.Active)
                .OrderBy(d => d.DepartmentName)
                .ToListAsync();

            var departmentNames = new List<string> { "(None)" };
            departmentNames.AddRange(_departments.Select(d => d.DepartmentName));
            DepartmentPicker.ItemsSource = departmentNames;
        }
        catch (Exception ex)
        {
            ShowError($"Failed to load user form: {ex.Message}");
        }
    }

    private async Task LoadUserAsync(int id)
    {
        if (_loadingUser)
            return;

        _loadingUser = true;
        try
        {
            _user = await _db.Users
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.UserID == id);

            if (_user is null)
            {
                ShowError("User not found.");
                return;
            }

            UserNameLabel.Text = _user.UserName;
            StatusInfoLabel.Text = $"Status: {_user.Status} \u2022 Failed attempts: {_user.FailedAttempts}";
            FullNameEntry.Text = _user.FullName;
            EmailEntry.Text = _user.Email;
            RolePicker.SelectedIndex = Array.IndexOf(_roles, _user.Role);

            var departmentIndex = _user.DepartmentID is int departmentId
                ? _departments.FindIndex(d => d.DepartmentID == departmentId)
                : -1;
            DepartmentPicker.SelectedIndex = departmentIndex >= 0 ? departmentIndex + 1 : 0;
            ErrorLabel.IsVisible = false;
        }
        catch (Exception ex)
        {
            ShowError($"Failed to load user: {ex.Message}");
        }
        finally
        {
            _loadingUser = false;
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

        if (_user is null)
        {
            ShowError("No user loaded.");
            return;
        }

        var fullName = (FullNameEntry.Text ?? string.Empty).Trim();
        var email = (EmailEntry.Text ?? string.Empty).Trim();
        var newPassword = PasswordEntry.Text ?? string.Empty;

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
        if (!string.IsNullOrEmpty(newPassword) && newPassword.Length < 6)
        {
            ShowError("A new password must be at least 6 characters.");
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

        var confirmed = await DisplayAlert(
            "Save User",
            $"Update {_user.UserName}?\nRole: {role}\n" +
            $"Password: {(string.IsNullOrEmpty(newPassword) ? "unchanged" : "changed")}",
            "Save",
            "Cancel");
        if (!confirmed)
            return;

        SaveButton.IsEnabled = false;
        try
        {
            await _usersService.UpdateAsync(
                _user.UserID,
                fullName,
                email,
                role,
                departmentId,
                string.IsNullOrEmpty(newPassword) ? null : newPassword,
                _session.CurrentUser.UserID);

            await DisplayAlert("Success", "User updated.", "OK");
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
            SaveButton.IsEnabled = true;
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
