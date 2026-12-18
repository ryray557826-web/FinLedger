using FinLedger.Application.Services;
using FinLedger.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FinLedger.Maui;

public partial class NewDepartmentPage : ContentPage
{
    private readonly AppSession _session;
    private readonly DepartmentsService _departmentsService;

    public NewDepartmentPage(AppSession session, DepartmentsService departmentsService)
    {
        InitializeComponent();
        _session = session;
        _departmentsService = departmentsService;
    }

    private async void OnSaveClicked(object sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;

        if (_session.CurrentUser is not { Status: RecordStatus.Active } actor)
        {
            ErrorLabel.Text = "An active user session is required to create a department.";
            ErrorLabel.IsVisible = true;
            return;
        }

        var code = (CodeEntry.Text ?? "").Trim();
        var name = (NameEntry.Text ?? "").Trim();

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorLabel.Text = "Code and Name are required.";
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
            var d = await _departmentsService.CreateAsync(code, name, actor.UserID);

            await DisplayAlert("Success", $"Department '{d.DepartmentCode}' created.", "OK");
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
