using FinLedger.Domain.Enums;
using Microsoft.Maui.Graphics;

namespace FinLedger.Maui;

public partial class AppShell : Shell
{
	private readonly bool _isAuditor;

	public AppShell(AppSession session)
	{
		InitializeComponent();

		var user = session.CurrentUser;
		var isSuperAdmin = user is { Status: RecordStatus.Active, Role: UserRole.SuperAdmin };
		var canViewAudit = user is { Status: RecordStatus.Active }
			&& (user.Role == UserRole.SuperAdmin || user.Role == UserRole.Auditor);
		_isAuditor = user is { Status: RecordStatus.Active, Role: UserRole.Auditor };

		UsersFlyout.IsVisible = isSuperAdmin;
		FiscalPeriodsFlyout.IsVisible = isSuperAdmin;
		AuditFlyout.IsVisible = canViewAudit;

		if (_isAuditor)
			ApplyReadOnlyMode();
	}

	private void ApplyReadOnlyMode()
	{
		foreach (var content in EnumerateContents())
		{
			if (IsWriteRoute(content.Route))
				content.IsVisible = false;
		}

		FlyoutHeader = new Label
		{
			Text = "READ-ONLY COMPLIANCE MODE\nCreate, edit, post, and delete actions are disabled for Auditors.",
			TextColor = Colors.White,
			BackgroundColor = Color.FromArgb("#9A3412"),
			FontAttributes = FontAttributes.Bold,
			FontSize = 12,
			Padding = new Thickness(16, 20)
		};

		Navigating += OnReadOnlyNavigating;
		Navigated += OnReadOnlyNavigated;
	}

	private IEnumerable<ShellContent> EnumerateContents()
	{
		foreach (var item in Items)
		{
			foreach (var section in item.Items)
			{
				foreach (var content in section.Items)
					yield return content;
			}
		}
	}

	private static bool IsWriteRoute(string? route)
	{
		if (string.IsNullOrWhiteSpace(route))
			return false;

		var last = route.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? route;
		last = last.Split('?')[0];

		return last.StartsWith("New", StringComparison.OrdinalIgnoreCase)
			|| last.StartsWith("Edit", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(last, "RecordPaymentPage", StringComparison.OrdinalIgnoreCase);
	}

	private async void OnReadOnlyNavigating(object? sender, ShellNavigatingEventArgs e)
	{
		if (!IsWriteRoute(e.Target?.Location.OriginalString))
			return;

		e.Cancel();
		await DisplayAlert(
			"Read-only mode",
			"Auditor accounts are restricted to read-only access. Create, edit, post, and delete actions are disabled.",
			"OK");
	}

	private void OnReadOnlyNavigated(object? sender, ShellNavigatedEventArgs e)
	{
		if (!_isAuditor || CurrentPage is not Page page)
			return;

		var title = string.IsNullOrWhiteSpace(page.Title) ? "FinLedger" : page.Title;
		Shell.SetTitleView(page, new Label
		{
			Text = $"READ-ONLY · {title}",
			TextColor = Colors.White,
			BackgroundColor = Color.FromArgb("#9A3412"),
			FontAttributes = FontAttributes.Bold,
			FontSize = 12,
			HorizontalTextAlignment = TextAlignment.Center,
			VerticalTextAlignment = TextAlignment.Center,
			Padding = new Thickness(12, 4)
		});
	}
}
