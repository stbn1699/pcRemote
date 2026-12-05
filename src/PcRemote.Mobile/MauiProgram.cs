using Microsoft.Maui.Handlers;
using ZXing.Net.Maui.Controls;

namespace PcRemote.Mobile;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseBarcodeReader()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

#if ANDROID
		// La télécommande affichée vient du PC : on s'assure que la page web a tout ce qu'il lui faut.
		WebViewHandler.Mapper.AppendToMapping("PcRemote", (handler, _) =>
		{
			var s = handler.PlatformView.Settings;
			s.JavaScriptEnabled = true;
			s.DomStorageEnabled = true;
			s.MediaPlaybackRequiresUserGesture = false;
			s.CacheMode = Android.Webkit.CacheModes.NoCache; // toujours la dernière version envoyée par le PC
			handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.ParseColor("#0F1115"));
		});
#endif

		return builder.Build();
	}
}
