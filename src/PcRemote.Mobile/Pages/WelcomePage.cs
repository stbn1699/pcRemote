namespace PcRemote.Mobile.Pages;

/// <summary>Écran d'accueil quand aucun PC n'est associé.</summary>
public sealed class WelcomePage : ContentPage
{
	public WelcomePage(string? message = null)
	{
		NavigationPage.SetHasNavigationBar(this, false);
		BackgroundColor = Theme.Bg;

		var scan = Theme.PrimaryButton("Scanner le QR code du PC");
		scan.Clicked += async (_, _) => await Navigation.PushAsync(new ScanPage());

		var content = new VerticalStackLayout
		{
			Spacing = 18,
			Padding = new Thickness(32, 0),
			VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Image { Source = "logo.png", WidthRequest = 96, HeightRequest = 96, HorizontalOptions = LayoutOptions.Center },
				new Label { Text = "PC Remote", FontSize = 30, FontFamily = "OpenSansSemibold", TextColor = Theme.Text, HorizontalTextAlignment = TextAlignment.Center },
				new Label
				{
					Text = "Lance PC Remote sur ton ordinateur, puis scanne le QR code affiché dans sa fenêtre.",
					FontSize = 16, TextColor = Theme.Muted, HorizontalTextAlignment = TextAlignment.Center,
				},
			},
		};

		if (!string.IsNullOrEmpty(message))
			content.Children.Add(new Border
			{
				BackgroundColor = Theme.Surface, StrokeThickness = 0, Padding = 14,
				StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
				Content = new Label { Text = message, FontSize = 14, TextColor = Theme.Text, HorizontalTextAlignment = TextAlignment.Center },
			});

		content.Children.Add(new BoxView { HeightRequest = 8, Color = Colors.Transparent });
		content.Children.Add(scan);
		Content = content;
	}
}
