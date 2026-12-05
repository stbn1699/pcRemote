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
		var window = new Window(new NavigationPage(start) { BarBackgroundColor = Theme.Bg });
		window.Created += async (_, _) =>
		{
			await Task.Delay(1500); // laisse l'écran s'afficher avant de proposer quoi que ce soit
			await OfferUpdateAsync(silentIfUpToDate: true);
		};
		window.Resumed += (_, _) => UpdatePage.WaitingForPermission?.Resume();
		return window;
	}

	/// <summary>Cherche une nouvelle version de l'app sur GitHub et propose de l'installer.</summary>
	public static async Task OfferUpdateAsync(bool silentIfUpToDate)
	{
		var release = await AppUpdater.CheckAsync();
		var page = Current?.Windows.FirstOrDefault()?.Page;
		if (page is null) return;

		if (release is null)
		{
			if (!silentIfUpToDate)
				await page.DisplayAlertAsync("PC Remote", $"L'app est à jour (version {AppUpdater.CurrentVersion}).", "OK");
			return;
		}

		var accept = await page.DisplayAlertAsync("Mise à jour disponible",
			$"PC Remote {release.Version} est disponible (tu as la {AppUpdater.CurrentVersion}). L'installer maintenant ?",
			"Mettre à jour", "Plus tard");
		if (accept) await page.Navigation.PushModalAsync(new UpdatePage(release));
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
