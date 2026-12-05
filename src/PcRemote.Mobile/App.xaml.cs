using PcRemote.Mobile.Pages;
using PcRemote.Mobile.Services;

namespace PcRemote.Mobile;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		UserAppTheme = AppTheme.Dark;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		// Déjà associé à un PC : on va directement à la télécommande.
		Page start = PairingStore.Load() is { } pc ? new RemotePage(pc) : new WelcomePage();
		return new Window(new NavigationPage(start) { BarBackgroundColor = Theme.Bg });
	}
}

public static class Nav
{
	/// <summary>Remplace tout l'écran par une nouvelle page (pas de retour arrière vers l'ancienne).</summary>
	public static void ResetTo(Page page)
	{
		var window = Application.Current?.Windows.FirstOrDefault();
		if (window is not null) window.Page = new NavigationPage(page) { BarBackgroundColor = Theme.Bg };
	}
}
