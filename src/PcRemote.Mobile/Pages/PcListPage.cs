using Microsoft.Maui.Controls.Shapes;
using PcRemote.Mobile.Services;

namespace PcRemote.Mobile.Pages;

/// <summary>
/// Les PC déjà associés : le dernier utilisé en haut, puis les autres, chacun avec son état (allumé ou non).
/// Un appui ouvre sa télécommande, sans rescanner de QR code.
/// </summary>
public sealed class PcListPage : ContentPage
{
	private static readonly Color Online = Color.FromArgb("#3DD68C");

	private readonly PcInfo? _current;
	private readonly VerticalStackLayout _list = new() { Spacing = 10 };

	/// <param name="current">Le PC dont la télécommande est ouverte derrière cette page, s'il y en a un.</param>
	public PcListPage(PcInfo? current = null)
	{
		_current = current;
		NavigationPage.SetHasNavigationBar(this, false);
		BackgroundColor = Theme.Bg;

		var scan = Theme.SecondaryButton(L.T("pairOtherPc"));
		scan.Clicked += async (_, _) => await Navigation.PushAsync(new ScanPage());

		Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Spacing = 18, Padding = new Thickness(20, 32, 20, 24),
				Children =
				{
					new Label { Text = L.T("myPcs"), FontSize = 26, FontFamily = "OpenSansSemibold", TextColor = Theme.Text },
					_list,
					scan,
				},
			},
		};
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Render();
	}

	private void Render()
	{
		var pcs = PairingStore.All();
		_list.Children.Clear();
		for (var i = 0; i < pcs.Count; i++)
		{
			if (i == 0) _list.Children.Add(Section(L.T("lastUsed")));
			if (i == 1) _list.Children.Add(Section(L.T("otherPcs")));
			_list.Children.Add(Card(pcs[i]));
		}
	}

	private static Label Section(string text) => new()
	{
		Text = text.ToUpperInvariant(), FontSize = 12, FontFamily = "OpenSansSemibold", TextColor = Theme.Muted,
		CharacterSpacing = 1, Margin = new Thickness(4, 8, 4, 0),
	};

	private View Card(PcInfo pc)
	{
		var dot = new Ellipse { WidthRequest = 12, HeightRequest = 12, Fill = Theme.Muted, VerticalOptions = LayoutOptions.Center };
		var status = new Label { Text = L.T("checking"), FontSize = 13, TextColor = Theme.Muted };
		var forget = new Button
		{
			Text = "✕", FontSize = 16, TextColor = Theme.Muted, BackgroundColor = Colors.Transparent,
			WidthRequest = 44, HeightRequest = 44, Padding = 0, VerticalOptions = LayoutOptions.Center,
		};
		forget.Clicked += async (_, _) => await ForgetAsync(pc);

		var grid = new Grid
		{
			ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
			ColumnSpacing = 14,
		};
		grid.Add(dot, 0);
		grid.Add(new VerticalStackLayout
		{
			Spacing = 2, VerticalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = pc.Name, FontSize = 17, FontFamily = "OpenSansSemibold", TextColor = Theme.Text, LineBreakMode = LineBreakMode.TailTruncation },
				status,
			},
		}, 1);
		grid.Add(forget, 2);

		var card = new Border
		{
			BackgroundColor = Theme.Surface, StrokeThickness = 0, Padding = new Thickness(16, 10, 6, 10),
			StrokeShape = new RoundRectangle { CornerRadius = 14 },
			Content = grid,
		};
		var tap = new TapGestureRecognizer();
		tap.Tapped += async (_, _) => await OpenAsync(pc);
		card.GestureRecognizers.Add(tap);

		_ = ShowStatusAsync(pc, dot, status);
		return card;
	}

	private static async Task ShowStatusAsync(PcInfo pc, Ellipse dot, Label status)
	{
		var online = await pc.PingAsync();
		MainThread.BeginInvokeOnMainThread(() =>
		{
			dot.Fill = online ? Online : Theme.Muted;
			status.Text = online ? L.T("online") : L.T("offline");
			status.TextColor = online ? Online : Theme.Muted;
		});
	}

	private async Task OpenAsync(PcInfo pc)
	{
		PairingStore.Use(pc);
		// Sa télécommande est déjà ouverte derrière : on y retourne simplement.
		if (_current is not null && _current.SameAs(pc)) await Navigation.PopToRootAsync();
		else Nav.ResetTo(new RemotePage(pc));
	}

	private async Task ForgetAsync(PcInfo pc)
	{
		if (!await DisplayAlertAsync(L.T("forgetPc"), L.T("forgetConfirm", pc.Name), L.T("forget"), L.T("cancel"))) return;
		PairingStore.Forget(pc);

		var left = PairingStore.All();
		if (left.Count == 0) Nav.ResetTo(new WelcomePage());
		// La télécommande ouverte derrière est celle du PC oublié : on ne doit plus pouvoir y revenir.
		else if (_current is not null && _current.SameAs(pc)) Nav.ResetTo(new PcListPage());
		else Render();
	}
}
