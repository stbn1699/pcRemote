using PcRemote.Mobile.Services;

namespace PcRemote.Mobile.Pages;

/// <summary>Téléchargement et installation d'une nouvelle version de l'app.</summary>
public sealed class UpdatePage : ContentPage
{
	private readonly AppRelease _release;
	private readonly ProgressBar _progress;
	private readonly Label _status;
	private readonly Button _action;
	private readonly CancellationTokenSource _cts = new();
	private bool _downloaded;

	/// <summary>Une installation attend l'autorisation Android : on la relance au retour dans l'app.</summary>
	public static UpdatePage? WaitingForPermission { get; private set; }

	public UpdatePage(AppRelease release)
	{
		_release = release;
		BackgroundColor = Theme.Bg;

		_progress = new ProgressBar { ProgressColor = Theme.Accent, Progress = 0 };
		_status = new Label { FontSize = 15, TextColor = Theme.Muted, HorizontalTextAlignment = TextAlignment.Center, Text = "Téléchargement…" };
		_action = Theme.PrimaryButton("Installer");
		_action.IsVisible = false;
		_action.Clicked += (_, _) => Install();

		var cancel = Theme.SecondaryButton("Plus tard");
		cancel.Clicked += async (_, _) => { _cts.Cancel(); WaitingForPermission = null; await Navigation.PopModalAsync(); };

		Content = new VerticalStackLayout
		{
			Spacing = 18, Padding = new Thickness(32, 0), VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Image { Source = "logo.png", WidthRequest = 72, HeightRequest = 72, HorizontalOptions = LayoutOptions.Center },
				new Label
				{
					Text = $"PC Remote {release.Version}", FontSize = 24, FontFamily = "OpenSansSemibold",
					TextColor = Theme.Text, HorizontalTextAlignment = TextAlignment.Center,
				},
				_progress, _status, _action, cancel,
			},
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (_downloaded) return;
		try
		{
			var progress = new Progress<double>(p => { _progress.Progress = p; _status.Text = $"Téléchargement… {p:P0}"; });
			await AppUpdater.DownloadAsync(_release, progress, _cts.Token);
			_downloaded = true;
			_progress.Progress = 1;
			Install();
		}
		catch (OperationCanceledException) { }
		catch (Exception)
		{
			_status.Text = "Le téléchargement a échoué. Vérifie la connexion Internet du téléphone et réessaie plus tard.";
		}
	}

	/// <summary>Appelé quand on revient dans l'app (ex. après avoir donné l'autorisation d'installer).</summary>
	public void Resume()
	{
		if (_downloaded) Install();
	}

	private void Install()
	{
#if ANDROID
		if (!UpdateInstaller.CanInstall)
		{
			WaitingForPermission = this;
			_status.Text = "Autorise PC Remote à installer des applis, puis reviens ici : l'installation se lancera.";
			_action.Text = "Autoriser";
			_action.IsVisible = true;
			UpdateInstaller.OpenInstallPermissionSettings();
			return;
		}
		WaitingForPermission = null;
		_status.Text = "Confirme l'installation dans la fenêtre d'Android.";
		_action.Text = "Installer";
		_action.IsVisible = true;
		UpdateInstaller.Install(AppUpdater.DownloadPath);
#endif
	}
}
