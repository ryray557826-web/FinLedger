using Microsoft.Extensions.DependencyInjection;

namespace FinLedger.Maui;

public partial class App : Microsoft.Maui.Controls.Application
{
	private readonly IServiceProvider _services;

	public App(IServiceProvider services)
	{
		InitializeComponent();
		_services = services;
	}

	protected override Microsoft.Maui.Controls.Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
	{
		return new Microsoft.Maui.Controls.Window(_services.GetRequiredService<LoginPage>());
	}
}
