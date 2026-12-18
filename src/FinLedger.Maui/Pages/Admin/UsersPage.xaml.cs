using FinLedger.Application.Services;
using FinLedger.Domain.Entities;
using FinLedger.Domain.Enums;
using FinLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class UsersPage : ContentPage
{
    private readonly FinLedgerDbContext _db;
    private readonly AppSession _session;
    private readonly UsersAdminService _usersService;
    private UserListItem? _selected;

    public UsersPage(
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
        ApplyAccessState();
        await LoadAsync();
    }

    private bool CanManage =>
        _session.CurrentUser is { Status: RecordStatus.Active, Role: UserRole.SuperAdmin };

    private void ApplyAccessState()
    {
        var canManage = CanManage;
        NewButton.IsVisible = canManage;
        EditButton.IsVisible = canManage;
        ToggleButton.IsVisible = canManage;
        UnlockButton.IsVisible = canManage;
    }

    private async Task LoadAsync()
    {
        try
        {
            if (_session.CurrentUser is null)
            {
                UsersList.ItemsSource = null;
                StatusLabel.Text = "Sign in to view users.";
                return;
            }

            var search = (SearchEntry.Text ?? string.Empty).Trim().ToLowerInvariant();
            var users = await _db.Users
                .Include(u => u.Department)
                .OrderBy(u => u.UserID)
                .ToListAsync();

            var rows = users
                .Where(u => search.Length == 0
                    || u.UserName.ToLowerInvariant().Contains(search)
                    || u.FullName.ToLowerInvariant().Contains(search))
                .Select(u => new UserListItem(u))
                .ToList();

            UsersList.ItemsSource = rows;
            _selected = null;

            StatusLabel.Text = CanManage
                ? $"Total: {rows.Count}"
                : $"Total: {rows.Count} \u2022 Read-only: only an active SuperAdmin can manage users.";
        }
        catch (Exception ex)
        {
            UsersList.ItemsSource = null;
            StatusLabel.Text = string.Empty;
            await DisplayAlert("Error", $"Failed to load users: {ex.Message}", "OK");
        }
    }

    private async void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        await LoadAsync();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selected = e.CurrentSelection.FirstOrDefault() as UserListItem;
    }

    private async void OnNewClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        await Shell.Current.GoToAsync("//NewUserPage");
    }

    private async void OnEditClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        if (_selected is null)
        {
            await DisplayAlert("No selection", "Please select a user to edit.", "OK");
            return;
        }

        await Shell.Current.GoToAsync($"//EditUserPage?userId={_selected.UserID}");
    }

    private async void OnToggleClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        if (_selected is null)
        {
            await DisplayAlert("No selection", "Please select a user to toggle status.", "OK");
            return;
        }

        if (_selected.UserID == _session.CurrentUser!.UserID)
        {
            await DisplayAlert(
                "Not allowed",
                "You cannot change the status of your own account.",
                "OK");
            return;
        }

        var target = _selected.Status == RecordStatus.Active
            ? RecordStatus.Inactive
            : RecordStatus.Active;

        var confirmed = await DisplayAlert(
            "Confirm Status Change",
            $"Set '{_selected.UserName}' to {target}?",
            "Yes",
            "No");
        if (!confirmed)
            return;

        try
        {
            await _usersService.ToggleStatusAsync(
                _selected.UserID, _session.CurrentUser!.UserID);
            await LoadAsync();
        }
        catch (InvalidOperationException ex)
        {
            await DisplayAlert("Not allowed", ex.Message, "OK");
        }
        catch (DbUpdateException ex)
        {
            await DisplayAlert("Save failed", ex.InnerException?.Message ?? ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
    }

    private async void OnUnlockClicked(object sender, EventArgs e)
    {
        if (!await EnsureCanManageAsync())
            return;

        if (_selected is null)
        {
            await DisplayAlert("No selection", "Please select a user to unlock.", "OK");
            return;
        }

        if (_selected.LockedUntil is null && _selected.FailedAttempts == 0)
        {
            await DisplayAlert("Info", "This account is not locked.", "OK");
            return;
        }

        var confirmed = await DisplayAlert(
            "Unlock Account",
            $"Clear failed login attempts and unlock '{_selected.UserName}'?",
            "Unlock",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await _usersService.UnlockAsync(
                _selected.UserID, _session.CurrentUser!.UserID);
            await LoadAsync();
            await DisplayAlert("Success", "Account unlocked.", "OK");
        }
        catch (InvalidOperationException ex)
        {
            await DisplayAlert("Not allowed", ex.Message, "OK");
        }
        catch (DbUpdateException ex)
        {
            await DisplayAlert("Save failed", ex.InnerException?.Message ?? ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlert("Error", ex.Message, "OK");
        }
    }

    private async Task<bool> EnsureCanManageAsync()
    {
        if (CanManage)
            return true;

        await DisplayAlert(
            "Read-only",
            "Only an active SuperAdmin can manage users.",
            "OK");
        return false;
    }
}

public sealed class UserListItem
{
    private readonly User _user;

    public UserListItem(User user) => _user = user;

    public int UserID => _user.UserID;
    public string UserName => _user.UserName;
    public string FullName => _user.FullName;
    public string Email => _user.Email;
    public string Summary => $"{_user.Role} \u2022 {_user.Status}";
    public string DepartmentName => _user.Department?.DepartmentName ?? "No department";
    public RecordStatus Status => _user.Status;
    public int FailedAttempts => _user.FailedAttempts;
    public DateTime? LockedUntil => _user.LockedUntil;

    public string LockStatus
    {
        get
        {
            if (_user.LockedUntil.HasValue && _user.LockedUntil.Value > DateTime.UtcNow)
                return $"Locked until {_user.LockedUntil.Value:yyyy-MM-dd HH:mm} UTC ({_user.FailedAttempts} failed attempts)";

            return _user.FailedAttempts > 0
                ? $"Unlocked ({_user.FailedAttempts} failed attempts)"
                : "Account OK";
        }
    }
}
