namespace PcRemote.Desktop.Remote;

/// <summary>
/// Petit "langage" d'interface envoyé au téléphone. Le téléphone ne connaît que ces briques
/// (screen, row, button, label) et dessine ce que le PC lui décrit.
/// Ajouter un écran (ex. télécommande YouTube) = ajouter une description ici, sans toucher au téléphone.
/// </summary>
public static class Ui
{
    public static Dictionary<string, object?> Screen(string id, string title, object theme, params object[] items) => new()
    {
        ["id"] = id,
        ["title"] = title,
        ["theme"] = theme,
        ["items"] = items,
    };

    /// <param name="icon">Petite image affichée à côté du titre (ex. l'icône de l'application).</param>
    public static Dictionary<string, object?> Screen(string id, string title, object theme, string icon, params object[] items)
    {
        var screen = Screen(id, title, theme, items);
        screen["icon"] = icon;
        return screen;
    }

    /// <param name="font">Police de la télécommande, servie par le PC (ex. "/fonts/JosefinSlab-Bold.ttf").</param>
    /// <param name="accent">Couleur de base : boutons appuyés, lueurs, OK de la croix.</param>
    /// <param name="edge">Couleur des contours des boutons et groupes (par défaut blanc translucide).</param>
    public static object Theme(string background = "#0f1115", string surface = "#1c2029", string accent = "#4f8cff", string text = "#f2f4f8",
                               string? font = null, string? edge = null)
        => Clean(new()
        {
            ["background"] = background, ["surface"] = surface, ["accent"] = accent, ["text"] = text, ["font"] = font, ["edge"] = edge,
        });

    public static object Row(params object[] items) => new { type = "row", items };

    /// <summary>Boutons collés sous un même titre, pour montrer qu'ils vont ensemble (ex. Volume : − | +).</summary>
    /// <param name="icon">Nom d'une icône connue de la page (ex. "volume").</param>
    public static object Group(string title, string? icon, params object[] items)
        => Clean(new() { ["type"] = "group", ["title"] = title, ["icon"] = icon, ["items"] = items });

    /// <param name="action">Identifiant envoyé au PC quand on appuie.</param>
    /// <param name="icon">Emoji ou texte court affiché en gros.</param>
    /// <param name="image">URL d'une image (remplace l'icône si présente).</param>
    /// <param name="repeat">Répète l'action tant que le bouton est maintenu.</param>
    /// <param name="svg">Nom d'une icône dessinée connue de la page (ex. "windows", "close").</param>
    /// <param name="style">"wide" : bouton bas et large, icône et libellé côte à côte ; "tool" : bouton moyen, icône au-dessus du libellé.</param>
    public static object Button(string action, string label, string? icon = null, string? image = null, bool repeat = false, string? color = null,
                                string? svg = null, string? style = null)
        => Clean(new()
        {
            ["type"] = "button",
            ["action"] = action,
            ["label"] = label,
            ["icon"] = icon,
            ["image"] = image,
            ["repeat"] = repeat ? true : null,
            ["color"] = color,
            ["svg"] = svg,
            ["style"] = style,
        });

    /// <summary>Zone de tuiles carrées (ex. « Applications »).</summary>
    public static object Apps(string title, params object[] tiles) => new { type = "apps", title, items = tiles };

    /// <summary>Tuile carrée avec une image (ex. le logo d'une application) et son nom dessous.</summary>
    /// <param name="color">Couleur de la lueur à l'appui (#RRGGBB).</param>
    public static object Tile(string action, string label, string image, string color)
        => new { type = "tile", action, label, image, color };

    /// <summary>
    /// Barre de recherche : le téléphone interroge /api/search/{search}?q=..., affiche la liste des résultats,
    /// et envoie <paramref name="action"/> avec l'identifiant du résultat touché.
    /// </summary>
    public static object Search(string search, string action, string placeholder)
        => new { type = "search", search, action, placeholder };

    /// <summary>
    /// Bouton qui ouvre l'explorateur de fichiers du PC sur le téléphone (servi par /api/browse/{browse}?path=...&amp;mode=...).
    /// Le fichier, le dossier ou le disque choisi est envoyé avec <paramref name="action"/> (valeur : son chemin).
    /// </summary>
    /// <param name="mode">"file" : choisir un fichier ; "folder" : choisir un dossier ; "disc" : choisir un disque.</param>
    public static object Browse(string browse, string mode, string action, string label, string? svg = null)
        => Clean(new() { ["type"] = "browse", ["browse"] = browse, ["mode"] = mode, ["action"] = action, ["label"] = label, ["svg"] = svg });

    /// <summary>Croix directionnelle avec un bouton OK au centre.</summary>
    public static object DPad(string up, string down, string left, string right, string ok)
        => new { type = "dpad", actions = new { up, down, left, right, ok } };

    /// <summary>
    /// Pavé tactile qui pilote la souris du PC (gestes interprétés par le téléphone, envoyés en messages "mouse"),
    /// avec en dessous les boutons de la souris : clic gauche, molette tactile (glisser pour défiler, centre = clic central) et clic droit.
    /// </summary>
    public static object Trackpad() => new { type = "trackpad" };

    /// <summary>
    /// Morceau en cours : pochette, titre, artiste et barre de progression (toucher la barre envoie <paramref name="seek"/>
    /// avec la position choisie, en secondes). Suit la valeur d'état <paramref name="bind"/>
    /// ({ running, title, artist, album, position, duration (ms), playing, volume, cover } ;
    /// sinon { running: false, launching } pendant l'ouverture de l'application, ou { running: false, closed } si elle est fermée).
    /// </summary>
    /// <param name="launch">Action qui ouvre l'application sur le PC (bouton affiché quand elle est fermée).</param>
    /// <param name="appName">Nom affiché pendant l'ouverture (« Ouverture de TIDAL sur le PC »), quand l'état contient launching.</param>
    /// <param name="compact">Sans pochette : titre et barre de lecture seulement (ex. une vidéo, qui n'a pas d'image à montrer).</param>
    public static object NowPlaying(string bind, string? seek = null, string? launch = null, string? appName = null, bool compact = false)
        => Clean(new()
        {
            ["type"] = "nowplaying", ["bind"] = bind, ["seek"] = seek, ["launch"] = launch, ["app"] = appName, ["compact"] = compact ? true : null,
        });

    /// <summary>
    /// Écran de chargement « Ouverture de <paramref name="appName"/> sur le PC… », affiché par-dessus la télécommande
    /// tant que la valeur d'état <paramref name="bind"/> contient launching (pour un écran sans <see cref="NowPlaying"/>).
    /// </summary>
    /// <param name="note">Texte sous le titre ; null : « … restera en arrière-plan ».</param>
    public static object Launching(string bind, string appName, string? note = null)
        => Clean(new() { ["type"] = "launching", ["bind"] = bind, ["app"] = appName, ["note"] = note });

    /// <summary>Texte affiché ; avec <paramref name="bind"/>, "{value}" est remplacé par la valeur d'état correspondante.</summary>
    public static object Label(string text, string? bind = null, string size = "md")
        => Clean(new() { ["type"] = "label", ["text"] = text, ["bind"] = bind, ["size"] = size });

    private static Dictionary<string, object?> Clean(Dictionary<string, object?> d)
    {
        foreach (var key in d.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList()) d.Remove(key);
        return d;
    }
}
