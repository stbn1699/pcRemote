using PcRemote.Mobile.Services;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace PcRemote.Mobile.Pages;

/// <summary>Scan du QR code affiché par PC Remote sur l'ordinateur.</summary>
public sealed class ScanPage : ContentPage
{
	private readonly CameraBarcodeReaderView _reader;
	private readonly Label _hint;
	private bool _done;

	public ScanPage()
	{
		NavigationPage.SetHasNavigationBar(this, false);
		BackgroundColor = Colors.Black;

		_reader = new CameraBarcodeReaderView
		{
			Options = new BarcodeReaderOptions { Formats = BarcodeFormat.QrCode, AutoRotate = true, Multiple = false },
			IsDetecting = false,
		};
		_reader.BarcodesDetected += OnDetected;

		_hint = new Label
		{
			Text = "Vise le QR code affiché dans la fenêtre PC Remote",
			TextColor = Colors.White, FontSize = 16, HorizontalTextAlignment = TextAlignment.Center,
		};

		var cancel = Theme.SecondaryButton("Annuler");
		cancel.Clicked += async (_, _) => await Navigation.PopAsync();

		var frame = new Border
		{
			WidthRequest = 260, HeightRequest = 260, Stroke = Theme.Accent, StrokeThickness = 3, BackgroundColor = Colors.Transparent,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 },
			HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
		};

		Content = new Grid
		{
			Children =
			{
				_reader,
				frame,
				new VerticalStackLayout
				{
					VerticalOptions = LayoutOptions.End, Padding = new Thickness(24, 0, 24, 40), Spacing = 18,
					Children = { _hint, cancel },
				},
			},
		};
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		var status = await Permissions.RequestAsync<Permissions.Camera>();
		if (status != PermissionStatus.Granted)
		{
			_hint.Text = "PC Remote a besoin de l'appareil photo pour scanner le QR code. Autorise-le dans les réglages Android de l'app.";
			return;
		}
		_reader.IsDetecting = true;
	}

	protected override void OnDisappearing()
	{
		_reader.IsDetecting = false;
		base.OnDisappearing();
	}

	private void OnDetected(object? sender, BarcodeDetectionEventArgs e)
	{
		if (_done) return;
		var pc = PairingStore.Parse(e.Results.FirstOrDefault()?.Value);

		MainThread.BeginInvokeOnMainThread(() =>
		{
			if (_done) return;
			if (pc is null)
			{
				_hint.Text = "Ce QR code ne vient pas de PC Remote. Vise celui affiché dans la fenêtre PC Remote.";
				return;
			}
			_done = true;
			_reader.IsDetecting = false;
			try { HapticFeedback.Default.Perform(HapticFeedbackType.Click); } catch { }
			PairingStore.Save(pc);
			Nav.ResetTo(new RemotePage(pc));
		});
	}
}
