using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Une application pilotable (YouTube, Netflix...) : une tuile sur l'écran d'accueil et sa propre télécommande.
/// Chaque application a sa couleur, qui sert de couleur de base à sa télécommande.
/// </summary>
/// <param name="Id">Préfixe des actions (ex. "youtube" → "youtube.open").</param>
/// <param name="Color">Couleur de l'application, en #RRGGBB (ex. "#FF0000").</param>
/// <param name="Icon">Image carrée servie par le PC (ex. "/apps/youtube.svg").</param>
public sealed record RemoteApp(string Id, string Name, string Color, string Icon)
{
    public string OpenAction => $"{Id}.open";

    /// <summary>Tuile carrée affichée dans la zone « Applications » de l'accueil.</summary>
    public object Tile() => Ui.Tile(OpenAction, Name, Icon, Color);

    /// <summary>Thème de la télécommande de l'application : fond sombre teinté, accent et contours à sa couleur.</summary>
    public object Theme() => Ui.Theme(
        background: Mix(Color, "#0f1115", 0.07),
        accent: Color,
        edge: Color + "70", // contours à ~45 % d'opacité
        font: Screens.Font);

    /// <summary>Mélange deux couleurs #RRGGBB (amount = part de la première).</summary>
    private static string Mix(string a, string b, double amount)
    {
        int Channel(string c, int i) => Convert.ToInt32(c.Substring(1 + i * 2, 2), 16);
        var rgb = Enumerable.Range(0, 3).Select(i => (int)Math.Round(Channel(a, i) * amount + Channel(b, i) * (1 - amount)));
        return "#" + string.Concat(rgb.Select(v => v.ToString("x2")));
    }
}

/// <summary>Ce que le PC affiche à l'écran quand on déclenche une action d'une application.</summary>
/// <param name="Icon">Nom d'une icône de la jauge (ex. "playpause", "captions"), ou null si <paramref name="Text"/> la remplace.</param>
/// <param name="Caption">Petit texte sous l'icône (ex. "Sous-titres").</param>
/// <param name="Text">Texte affiché en gros à la place de l'icône (ex. "+5").</param>
/// <param name="Color">Couleur de l'application (#RRGGBB).</param>
public sealed record ActionFeedback(string? Icon, string Caption, string? Text = null, string Color = "#4F8CFF");
