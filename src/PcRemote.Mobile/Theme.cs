namespace PcRemote.Mobile;

/// <summary>Couleurs des écrans natifs de l'app (accueil, scan). La télécommande, elle, prend le style envoyé par le PC.</summary>
public static class Theme
{
	public static readonly Color Bg = Color.FromArgb("#0F1115");
	public static readonly Color Surface = Color.FromArgb("#1C2029");
	public static readonly Color Accent = Color.FromArgb("#4F8CFF");
	public static readonly Color Text = Color.FromArgb("#F2F4F8");
	public static readonly Color Muted = Color.FromArgb("#8B93A5");

	public static Button PrimaryButton(string text) => new()
	{
		Text = text, BackgroundColor = Accent, TextColor = Colors.White,
		FontFamily = "OpenSansSemibold", FontSize = 16, CornerRadius = 14, HeightRequest = 54,
	};

	public static Button SecondaryButton(string text) => new()
	{
		Text = text, BackgroundColor = Surface, TextColor = Text,
		FontSize = 15, CornerRadius = 14, HeightRequest = 50,
	};
}
