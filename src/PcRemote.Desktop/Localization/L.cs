using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows.Markup;

namespace PcRemote.Desktop;

/// <summary>
/// Textes de l'application dans la langue de Windows. Chaque langue est un fichier Lang/&lt;code&gt;.json (clé → texte),
/// embarqué dans l'exe. Un texte absent d'une langue est pris en anglais, puis en français.
/// Les clés « phone.* » sont envoyées à la page du téléphone, qui suit donc la langue du PC.
/// </summary>
public static class L
{
    /// <summary>Langues traduites (code ISO à deux lettres).</summary>
    public static readonly IReadOnlyList<string> Languages = ["fr", "en", "es", "pt", "it", "de", "ru", "ar", "ja", "zh"];

    /// <summary>
    /// Langue utilisée : celle de Windows si elle est traduite, sinon l'anglais.
    /// La variable d'environnement PCREMOTE_LANG (ex. "ar") la remplace, pour essayer une langue sans changer celle de Windows.
    /// </summary>
    public static string Language { get; } = Pick(CultureInfo.CurrentUICulture);

    /// <summary>Langue qui s'écrit de droite à gauche (arabe).</summary>
    public static bool IsRightToLeft => Language == "ar";

    private static readonly Dictionary<string, string> Strings = Load(Language);
    private static readonly Dictionary<string, string> English = Language == "en" ? Strings : Load("en");
    private static readonly Dictionary<string, string> French = Language == "fr" ? Strings : Load("fr");

    private static string Pick(CultureInfo culture)
    {
        if (Environment.GetEnvironmentVariable("PCREMOTE_LANG") is { } forced && Languages.Contains(forced)) return forced;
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

    /// <summary>Texte de <paramref name="key"/> (la clé elle-même si elle n'existe nulle part).</summary>
    public static string T(string key) =>
        Strings.TryGetValue(key, out var s) || English.TryGetValue(key, out s) || French.TryGetValue(key, out s) ? s : key;

    /// <summary>Texte de <paramref name="key"/>, où {0}, {1}... sont remplacés par <paramref name="args"/>.</summary>
    public static string T(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

    /// <summary>Textes de la page du téléphone (clés « phone.* », sans ce préfixe).</summary>
    public static Dictionary<string, string> Phone() =>
        French.Keys.Concat(English.Keys).Concat(Strings.Keys).Distinct()
            .Where(k => k.StartsWith("phone.", StringComparison.Ordinal))
            .ToDictionary(k => k["phone.".Length..], T);
}

/// <summary>Texte traduit dans le XAML : Text="{l:T win.tab.home}".</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(key);
}
