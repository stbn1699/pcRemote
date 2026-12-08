using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace PcRemote.Mobile;

/// <summary>
/// Textes de l'app dans la langue du téléphone (ses écrans s'affichent avant d'être relié à un PC ;
/// la télécommande elle-même est servie par le PC, dans la langue du PC).
/// Une langue par fichier Lang/&lt;code&gt;.json, embarqué ; un texte absent est pris en anglais, puis en français.
/// </summary>
public static class L
{
	private static readonly string[] Languages = ["fr", "en", "es", "pt", "it", "de", "ru", "ar", "ja", "zh"];

	public static string Language { get; } = Pick(CultureInfo.CurrentUICulture);

	private static readonly Dictionary<string, string> Strings = Load(Language);
	private static readonly Dictionary<string, string> English = Load("en");
	private static readonly Dictionary<string, string> French = Load("fr");

	private static string Pick(CultureInfo culture)
	{
		for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
			if (Languages.Contains(c.TwoLetterISOLanguageName)) return c.TwoLetterISOLanguageName;
		return "en";
	}

	private static Dictionary<string, string> Load(string language)
	{
		using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"lang/{language}.json");
		if (stream is null) return [];
		return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
	}

	public static string T(string key) =>
		Strings.TryGetValue(key, out var s) || English.TryGetValue(key, out s) || French.TryGetValue(key, out s) ? s : key;

	public static string T(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);
}
