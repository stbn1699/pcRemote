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
        Shortcut("playpause", new("playpause", L.T("remote.playPause")), Keyboard.Key('K'));
        Shortcut("back5", new(null, L.T("osd.seconds"), Text: "−5"), Keyboard.Left);
        Shortcut("forward5", new(null, L.T("osd.seconds"), Text: "+5"), Keyboard.Right);
        Shortcut("previous", new("previous", L.T("remote.previousVideo")), Keyboard.Key('P'), Keyboard.Shift);
        Shortcut("next", new("next", L.T("remote.nextVideo")), Keyboard.Key('N'), Keyboard.Shift);
        Shortcut("volume.up", new("volume-up", L.T("remote.volume") + " +"), Keyboard.Up); // volume du lecteur YouTube, pas celui du PC
        Shortcut("volume.down", new("volume-down", L.T("remote.volume") + " −"), Keyboard.Down);
        Shortcut("fullscreen", new("fullscreen", L.T("remote.fullscreen")), Keyboard.Key('F'));
        Shortcut("cinema", new("cinema", L.T("remote.cinema")), Keyboard.Key('T'));
        Shortcut("captions", new("captions", L.T("remote.captions")), Keyboard.Key('C'));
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
        ActionDone?.Invoke(new ActionFeedback("play", L.T("osd.newVideo"), Color: App.Color));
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
        Ui.Search(App.Id, $"{App.Id}.play", L.T("remote.searchOn", App.Name)),
        Ui.Group(L.T("remote.playback"), icon: "play",
            Ui.Button("youtube.back5", L.T("remote.back5"), icon: "−5", repeat: true),
            Ui.Button("youtube.playpause", L.T("remote.playPause"), svg: "playpause"),
            Ui.Button("youtube.forward5", L.T("remote.forward5"), icon: "+5", repeat: true)),
        Ui.Row(
            Ui.Group(L.T("remote.video"), icon: "next",
                Ui.Button("youtube.previous", L.T("remote.previousVideo"), svg: "previous"),
                Ui.Button("youtube.next", L.T("remote.nextVideo"), svg: "next")),
            Ui.Group(L.T("remote.volume"), icon: "volume",
                Ui.Button("youtube.volume.down", L.T("remote.volumeDown"), icon: "−", repeat: true),
                Ui.Button("youtube.volume.up", L.T("remote.volumeUp"), icon: "+", repeat: true))),
        Ui.Row(
            Ui.Button("youtube.fullscreen", L.T("remote.fullscreen"), svg: "fullscreen", style: "tool"),
            Ui.Button("youtube.cinema", L.T("remote.cinema"), svg: "cinema", style: "tool"),
            Ui.Button("youtube.captions", L.T("remote.captions"), svg: "captions", style: "tool")),
        Ui.Button("home", L.T("remote.back"), svg: "back", style: "wide"));
}
