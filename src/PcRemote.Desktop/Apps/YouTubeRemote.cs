using PcRemote.Desktop.Input;
using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Télécommande YouTube : la tuile met YouTube au premier plan (fenêtre et onglet) ou l'ouvre,
/// puis chaque bouton envoie au navigateur le raccourci clavier YouTube correspondant.
/// </summary>
public sealed class YouTubeRemote
{
    public static readonly RemoteApp App = new("youtube", "YouTube", "#FF0000", "/apps/youtube.svg");
    private const string Url = "https://www.youtube.com";
    private const string PlayerId = "movie_player"; // id du lecteur dans la page YouTube

    private readonly RemoteHub _hub;

    /// <summary>Une action vient d'être envoyée à YouTube : le PC l'affiche à l'écran.</summary>
    public event Action<ActionFeedback>? ActionDone;

    public YouTubeRemote(RemoteHub hub)
    {
        _hub = hub;
        hub.Register(App.OpenAction, Open);

        // Recherche : faite par le PC, affichée sur le téléphone ; la vidéo touchée s'ouvre dans l'onglet YouTube.
        hub.RegisterSearch(App.Id, async (query, ct) => await YouTubeSearch.SearchAsync(query, ct));
        hub.Register($"{App.Id}.play", Play);

        // Raccourcis clavier de YouTube, et ce qu'on affiche à l'écran du PC pour chacun
        Shortcut("playpause", new("playpause", "Lecture / pause"), Keyboard.Key('K'));
        Shortcut("back5", new(null, "secondes", Text: "−5"), Keyboard.Left);
        Shortcut("forward5", new(null, "secondes", Text: "+5"), Keyboard.Right);
        Shortcut("previous", new("previous", "Vidéo précédente"), Keyboard.Key('P'), Keyboard.Shift);
        Shortcut("next", new("next", "Vidéo suivante"), Keyboard.Key('N'), Keyboard.Shift);
        Shortcut("volume.up", new("volume-up", "Volume +"), Keyboard.Up); // volume du lecteur YouTube, pas celui du PC
        Shortcut("volume.down", new("volume-down", "Volume −"), Keyboard.Down);
        Shortcut("fullscreen", new("fullscreen", "Plein écran"), Keyboard.Key('F'));
        Shortcut("cinema", new("cinema", "Mode cinéma"), Keyboard.Key('T'));
        Shortcut("captions", new("captions", "Sous-titres"), Keyboard.Key('C'));
    }

    /// <summary>Titre d'une fenêtre ou d'un onglet YouTube (ex. « Ma vidéo - YouTube », « (3) YouTube »).</summary>
    private static bool IsYouTube(string title) =>
        title.Contains("YouTube", StringComparison.OrdinalIgnoreCase) && !title.Contains("YouTube Music", StringComparison.OrdinalIgnoreCase);

    private void Open()
    {
        _ = _hub.ShowScreenAsync(Screen());
        BrowserTabs.FocusOrOpen(IsYouTube, Url);
    }

    private void Play(string? videoId)
    {
        if (!YouTubeSearch.IsVideoId(videoId)) return; // on n'ouvre jamais une adresse venue d'ailleurs
        BrowserTabs.OpenInTab(IsYouTube, $"https://www.youtube.com/watch?v={videoId}");
        ActionDone?.Invoke(new ActionFeedback("play", "Nouvelle vidéo", Color: App.Color));
    }

    private void Shortcut(string name, ActionFeedback feedback, ushort key, params ushort[] modifiers) => _hub.Register($"{App.Id}.{name}", () =>
    {
        // Si on a changé de fenêtre entre-temps, on revient d'abord sur YouTube (sans jamais taper dans une autre appli).
        if (!BrowserTabs.Focus(IsYouTube)) return;
        // Les flèches n'agissent sur la vidéo que si le lecteur a le focus (sinon ↑/↓ font défiler la page).
        if (key is Keyboard.Up or Keyboard.Down or Keyboard.Left or Keyboard.Right) BrowserTabs.FocusPageElement(PlayerId);
        Keyboard.Press(key, modifiers);
        ActionDone?.Invoke(feedback with { Color = App.Color });
    });

    public static object Screen() => Ui.Screen(
        id: App.Id,
        title: App.Name,
        theme: App.Theme(),
        icon: App.Icon,
        Ui.Search(App.Id, $"{App.Id}.play", "Rechercher sur YouTube"),
        Ui.Group("Lecture", icon: "play",
            Ui.Button("youtube.back5", "Reculer de 5 s", icon: "−5", repeat: true),
            Ui.Button("youtube.playpause", "Lecture / pause", svg: "playpause"),
            Ui.Button("youtube.forward5", "Avancer de 5 s", icon: "+5", repeat: true)),
        Ui.Row(
            Ui.Group("Vidéo", icon: "next",
                Ui.Button("youtube.previous", "Vidéo précédente", svg: "previous"),
                Ui.Button("youtube.next", "Vidéo suivante", svg: "next")),
            Ui.Group("Volume", icon: "volume",
                Ui.Button("youtube.volume.down", "Baisser le volume", icon: "−", repeat: true),
                Ui.Button("youtube.volume.up", "Monter le volume", icon: "+", repeat: true))),
        Ui.Row(
            Ui.Button("youtube.fullscreen", "Plein écran", svg: "fullscreen", style: "tool"),
            Ui.Button("youtube.cinema", "Mode cinéma", svg: "cinema", style: "tool"),
            Ui.Button("youtube.captions", "Sous-titres", svg: "captions", style: "tool")),
        Ui.Button("home", "Retour", svg: "back", style: "wide"));
}
