using PcRemote.Mobile.Services;

namespace PcRemote.Mobile.Pages;

/// <summary>
/// La télécommande. Son contenu (boutons, couleurs, écrans) est entièrement fourni par le PC :
/// l'app n'a pas besoin d'être mise à jour quand on ajoute des fonctions côté PC.
/// </summary>
public sealed class RemotePage : ContentPage
{
	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

	private readonly PcInfo _pc;
	private readonly WebView _web;
	private readonly VerticalStackLayout _overlay;
	private readonly ActivityIndicator _spinner;
	private readonly Label _title;
	private readonly Label _detail;
	private readonly Button _retry;
	private readonly Button _repair;
	private CancellationTokenSource? _retryLoop;
	private bool _loaded;

	public RemotePage(PcInfo pc)
	{
		_pc = pc;
		NavigationPage.SetHasNavigationBar(this, false);
		BackgroundColor = Theme.Bg;

		_web = new WebView { IsVisible = false, BackgroundColor = Theme.Bg };
		_web.Navigating += OnWebNavigating;
		_web.Navigated += OnWebNavigated;

		_spinner = new ActivityIndicator { Color = Theme.Accent, IsRunning = true, HeightRequest = 40 };
		_title = new Label { FontSize = 20, FontFamily = "OpenSansSemibold", TextColor = Theme.Text, HorizontalTextAlignment = TextAlignment.Center };
		_detail = new Label { FontSize = 15, TextColor = Theme.Muted, HorizontalTextAlignment = TextAlignment.Center };
		_retry = Theme.PrimaryButton(L.T("retry"));
		_retry.Clicked += async (_, _) => await ConnectAsync();
		_repair = Theme.SecondaryButton(L.T("pairOtherPc"));
		_repair.Clicked += async (_, _) => await Navigation.PushAsync(new ScanPage());

		_overlay = new VerticalStackLayout
		{
			Spacing = 16, Padding = new Thickness(32, 0), VerticalOptions = LayoutOptions.Center,
			Children = { _spinner, _title, _detail, _retry, _repair },
		};

		Content = new Grid { Children = { _web, _overlay } };
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (!_loaded) await ConnectAsync();
	}

	protected override void OnDisappearing()
	{
		_retryLoop?.Cancel();
		base.OnDisappearing();
	}

	/// <summary>Vérifie que le PC répond, puis charge la télécommande qu'il fournit.</summary>
	private async Task ConnectAsync()
	{
		_retryLoop?.Cancel();
		ShowConnecting();

		if (await PingAsync())
		{
			_web.Source = _pc.RemoteUrl;
			return;
		}

		ShowFailure();
		// Réessaie tout seul en arrière-plan : dès que PC Remote est lancé sur le PC, on se connecte.
		var loop = _retryLoop = new CancellationTokenSource();
		try
		{
			while (!loop.IsCancellationRequested)
			{
				await Task.Delay(4000, loop.Token);
				if (await PingAsync()) { await ConnectAsync(); return; }
			}
		}
		catch (OperationCanceledException) { }
	}

	private async Task<bool> PingAsync()
	{
		try { return (await Http.GetStringAsync($"{_pc.BaseUrl}/ping")).Trim() == "pcremote"; }
		catch { return false; }
	}

	private void ShowConnecting()
	{
		_web.IsVisible = false;
		_overlay.IsVisible = true;
		_spinner.IsVisible = _spinner.IsRunning = true;
		_title.Text = L.T("connecting", _pc.Name);
		_detail.Text = "";
		_retry.IsVisible = _repair.IsVisible = false;
	}

	private void ShowFailure()
	{
		_web.IsVisible = false;
		_overlay.IsVisible = true;
		_spinner.IsVisible = _spinner.IsRunning = false;
		_title.Text = L.T("notResponding", _pc.Name);
		_detail.Text = L.T("notRespondingDetail");
		_retry.IsVisible = _repair.IsVisible = true;
	}

	private void OnWebNavigated(object? sender, WebNavigatedEventArgs e)
	{
		if (e.Result == WebNavigationResult.Success)
		{
			_loaded = true;
			_overlay.IsVisible = false;
			_web.IsVisible = true;
		}
		else
		{
			_loaded = false;
			_ = ConnectAsync();
		}
	}

	/// <summary>La page du PC peut parler à l'app avec des liens pcremote://...</summary>
	private async void OnWebNavigating(object? sender, WebNavigatingEventArgs e)
	{
		if (!e.Url.StartsWith("pcremote://", StringComparison.OrdinalIgnoreCase)) return;
		e.Cancel = true;

		switch (new Uri(e.Url).Host)
		{
			case "unpaired":
				PairingStore.Clear();
				Nav.ResetTo(new WelcomePage(L.T("codeChanged")));
				break;

			case "menu":
				var choice = await DisplayActionSheetAsync($"{_pc.Name} · app v{AppUpdater.CurrentVersion}", L.T("cancel"), null,
					L.T("pairOtherPc"), L.T("reload"), L.T("checkUpdates"));
				if (choice == L.T("pairOtherPc")) await Navigation.PushAsync(new ScanPage());
				else if (choice == L.T("reload")) { _loaded = false; await ConnectAsync(); }
				else if (choice == L.T("checkUpdates")) await App.OfferUpdateAsync(silentIfUpToDate: false);
				break;
		}
	}
}
