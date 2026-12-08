using System.Globalization;
using System.IO;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.Settings;

namespace PcRemote.Desktop.Apps.Vlc;

/// <summary>
/// Télécommande VLC. La tuile ouvre VLC ; si rien n'y est chargé, le téléphone propose d'ouvrir un fichier, un dossier
/// ou un disque, choisis dans un explorateur du PC. La télécommande s'adapte ensuite à ce qui est lu : vidéo, musique,
/// images ou disque (DVD, Blu-ray, avec la croix pour leurs menus).
/// </summary>
public sealed class VlcRemote
{
    public static readonly RemoteApp App = new("vlc", "VLC", "#FF8800", "/apps/vlc.svg");

    /// <summary>Ce que montre la télécommande.</summary>
    private enum View { Choose, Video, Audio, Image, Disc }

    private const int VolumeStep = 13;      // volume de VLC : 256 = 100 %, soit ~5 % par appui
    private const int MaxVolume = 320;      // 125 %, comme la glissière de VLC
    private static readonly double[] Rates = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 3];

    private readonly RemoteHub _hub;
    private readonly VlcClient _vlc;

    private View _shown = View.Choose;      // écran affiché sur le téléphone
    private bool _choosing;                 // « Ouvrir autre chose » : on reste sur le choix même si quelque chose est chargé
    private int _itemId = -1;               // élément en cours dans la liste de lecture de VLC
    private string _itemUri = "";
    private int _itemIndex, _itemCount;
    private int _queueVersion;              // change à chaque ouverture : arrête l'ajout en cours des images d'un dossier
    private byte[]? _cover;
    private int _coverVersion;
    private DateTime? _launchStarted;       // VLC ouvert par la télécommande et pas encore prêt : écran de chargement

    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MinLaunchScreen = TimeSpan.FromSeconds(1.2); // sinon l'écran de chargement ne fait que clignoter
    private bool IsLaunching => _launchStarted is { } start && DateTime.UtcNow - start < LaunchTimeout;

    public VlcRemote(RemoteHub hub, AppSettings settings)
    {
        _hub = hub;
        _vlc = new VlcClient(() => settings.PairingToken, settings.Port + 1000);

        hub.Register(App.OpenAction, () => _ = OpenAsync());
        hub.Register("vlc.choose", () => { _choosing = true; Show(View.Choose); });
        hub.Register("vlc.resume", () => { _choosing = false; _ = RefreshScreenAsync(); });

        // Ouvrir : chemins choisis dans l'explorateur du téléphone (vérifiés ici, jamais pris tels quels).
        hub.RegisterBrowse(App.Id, (path, mode) => MediaBrowser.Browse(path, mode));
        hub.Register("vlc.open.file", path => _ = OpenFileAsync(path));
        hub.Register("vlc.open.folder", path => _ = OpenFolderAsync(path));
        hub.Register("vlc.open.disc", path => _ = OpenDiscAsync(path));

        // Lecture
        Command("playpause", async s => await _vlc.CommandAsync(s is { Stopped: true } && _itemCount > 0 ? "pl_play" : "pl_pause"));
        Command("stop", _ => _vlc.CommandAsync("pl_stop"));
        hub.Register("vlc.slideshow", ToggleSlideshow);
        Command("next", _ => _vlc.CommandAsync("pl_next"));
        Command("previous", _ => _vlc.CommandAsync("pl_previous"));
        Command("back", _ => Seek("-10s"));
        Command("forward", _ => Seek("+10s"));
        Command("back60", _ => Seek("-1m"));
        Command("forward60", _ => Seek("+1m"));
        hub.Register("vlc.seek", value =>
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 0 and < 864000)
                Wait(Seek(((int)seconds).ToString(CultureInfo.InvariantCulture)));
        });
        Command("volume.up", s => _vlc.CommandAsync($"volume&val={Math.Min(MaxVolume, (s?.Volume ?? 256) + VolumeStep)}"));
        Command("volume.down", s => _vlc.CommandAsync($"volume&val={Math.Max(0, (s?.Volume ?? 256) - VolumeStep)}"));
        Command("speed.up", s => Rate(s, +1));
        Command("speed.down", s => Rate(s, -1));
        // VLC ne passe pas en plein écran sans rien à afficher (et ne sort plus du plein écran vide qu'au clavier).
        Command("fullscreen", s => s is { Stopped: false } ? _vlc.CommandAsync("fullscreen") : Task.FromResult(false));
        Command("random", _ => _vlc.CommandAsync("pl_random"));
        // Répéter : rien → toute la liste → ce titre → rien.
        Command("repeat", async s =>
        {
            if (s is { Loop: false, Repeat: false }) await _vlc.CommandAsync("pl_loop");
            else if (s is { Loop: true }) { await _vlc.CommandAsync("pl_loop"); await _vlc.CommandAsync("pl_repeat"); }
            else await _vlc.CommandAsync("pl_repeat");
            return true;
        });

        // Raccourcis de VLC (il affiche lui-même le résultat à l'écran)
        Key("audiotrack", "audio-track");
        Key("subtitle", "subtitle-track");
        Key("chapter.next", "chapter-next");
        Key("chapter.previous", "chapter-prev");
        Key("menu", "disc-menu");
        Key("nav.up", "nav-up");
        Key("nav.down", "nav-down");
        Key("nav.left", "nav-left");
        Key("nav.right", "nav-right");
        Key("nav.ok", "nav-activate");

        hub.RegisterState(App.Id, ReadStateAsync);
        hub.RegisterState("vlcnote", ReadNoteAsync);
        hub.RegisterImage("vlc-cover", () => _cover);
    }

    // ---- Ouverture ----------------------------------------------------------

    private async Task OpenAsync()
    {
        _choosing = false;
        var status = VlcClient.AnyVlcRunning() ? await _vlc.StatusAsync() : null;
        if (status is null)
        {
            // La tuile ouvre VLC : écran de chargement sur le téléphone jusqu'à ce que VLC soit devant et réponde.
            if (!IsLaunching) Launch();
            Show(View.Choose, force: true);
            return;
        }
        _vlc.BringToFront(); // déjà ouvert : on le remet devant s'il est caché derrière d'autres fenêtres
        Show(status.Stopped ? View.Choose : ViewOf(status, _itemUri));
        await RefreshScreenAsync();
    }

    private async Task OpenFileAsync(string? path)
    {
        if (MediaBrowser.Normalize(path) is not { } file || !File.Exists(file) || MediaBrowser.KindOf(file) == MediaKind.None) return;
        if (MediaBrowser.KindOf(file) != MediaKind.Image)
        {
            await PlayAsync(new Uri(file).AbsoluteUri, null, Guess(MediaBrowser.KindOf(file)));
            return;
        }

        // Une image reste affichée jusqu'à « suivante » (sinon VLC passe à la suite au bout de 10 s) ;
        // les autres images du dossier sont ajoutées derrière, pour les parcourir avec précédente / suivante.
        const string option = "image-duration=-1";
        var images = MediaBrowser.ImagesBeside(file);
        if (!await PlayAsync(new Uri(file).AbsoluteUri, option, View.Image)) return;
        var queued = Interlocked.Increment(ref _queueVersion);
        foreach (var image in images.Skip(1))
        {
            if (queued != _queueVersion) return; // autre chose a été ouvert entre-temps
            await _vlc.CommandAsync($"in_enqueue&input={Uri.EscapeDataString(new Uri(image).AbsoluteUri)}&option={Uri.EscapeDataString(option)}");
        }
    }

    // ---- Diaporama : VLC garde chaque image affichée, c'est donc le PC qui passe à la suivante. ----

    private const int SlideSeconds = 5;
    private CancellationTokenSource? _slideshow;

    private void ToggleSlideshow()
    {
        if (StopSlideshow()) return;
        var cts = _slideshow = new CancellationTokenSource();
        _ = RunSlideshowAsync(cts.Token);
    }

    private bool StopSlideshow()
    {
        if (Interlocked.Exchange(ref _slideshow, null) is not { } cts) return false;
        cts.Cancel();
        return true;
    }

    private async Task RunSlideshowAsync(CancellationToken ct)
    {
        try
        {
            await _vlc.CommandAsync("pl_next", ct); // démarre tout de suite, comme le bouton lecture
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(SlideSeconds), ct);
                // Fin de la liste (toutes les images vues), VLC fermé, ou autre chose que des images : on arrête.
                if (await _vlc.StatusAsync(ct: ct) is not { Stopped: false } || _shown != View.Image || _itemIndex >= _itemCount) break;
                await _vlc.CommandAsync("pl_next", ct);
            }
        }
        catch (OperationCanceledException) { }
        if (_slideshow?.Token == ct) StopSlideshow();
    }

    private async Task OpenFolderAsync(string? path)
    {
        if (MediaBrowser.Normalize(path) is not { } dir || !Directory.Exists(dir)) return;
        // VLC lit le dossier dans l'ordre des noms, sous-dossiers compris.
        await PlayAsync(new Uri(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar).AbsoluteUri, null, View.Video);
    }

    private async Task OpenDiscAsync(string? path)
    {
        if (MediaBrowser.Normalize(path) is not { } root || root.Length > 3 || !Directory.Exists(root)) return;
        var drive = root[..2].ToUpperInvariant(); // "E:"
        var type = MediaBrowser.DiscType(root);
        var uri = type switch { "dvd" => $"dvd:///{drive}/", "bluray" => $"bluray:///{drive}/", "cdda" => $"cdda:///{drive}/", _ => new Uri(root).AbsoluteUri };
        await PlayAsync(uri, null, type == "cdda" ? View.Audio : type == "data" ? View.Video : View.Disc);
    }

    /// <summary>Vide la liste de lecture de VLC et lit <paramref name="uri"/> ; ouvre VLC si besoin.</summary>
    private async Task<bool> PlayAsync(string uri, string? option, View guess)
    {
        _choosing = false;
        StopSlideshow();
        Interlocked.Increment(ref _queueVersion); // arrête l'ajout des images d'un dossier ouvert juste avant
        if (await _vlc.StatusAsync() is null)
        {
            if (!IsLaunching && !Launch()) return false;
            while (IsLaunching && await _vlc.StatusAsync() is null) await Task.Delay(250); // VLC démarre
        }
        await _vlc.CommandAsync("pl_empty");
        var command = $"in_play&input={Uri.EscapeDataString(uri)}" + (option is null ? "" : $"&option={Uri.EscapeDataString(option)}");
        if (!await _vlc.CommandAsync(command)) return false;
        _itemId = -1; // relu au prochain état
        Show(guess);
        return true;
    }

    /// <summary>
    /// Ouvre VLC et le met au premier plan dès que sa fenêtre apparaît. Le téléphone affiche l'écran de chargement
    /// jusque-là (et jusqu'à ce que VLC réponde), comme pour TIDAL.
    /// </summary>
    private bool Launch()
    {
        var started = DateTime.UtcNow;
        _launchStarted = started;
        if (!_vlc.Launch()) { _launchStarted = null; return false; }
        _ = FinishLaunchAsync(started);
        return true;
    }

    private async Task FinishLaunchAsync(DateTime started)
    {
        await _vlc.BringLaunchedToFrontAsync(LaunchTimeout);
        while (DateTime.UtcNow - started < LaunchTimeout && await _vlc.StatusAsync() is null) await Task.Delay(250);
        var shown = DateTime.UtcNow - started;
        if (shown < MinLaunchScreen) await Task.Delay(MinLaunchScreen - shown);
        if (_launchStarted == started) _launchStarted = null; // pas relancé entre-temps
    }

    private static View Guess(MediaKind kind) => kind switch { MediaKind.Audio => View.Audio, MediaKind.Image => View.Image, _ => View.Video };

    // ---- Commandes ----------------------------------------------------------

    /// <summary>Commande qui a besoin de l'état actuel (ex. volume actuel pour le monter).</summary>
    private void Command(string name, Func<VlcStatus?, Task<bool>> run) => _hub.Register($"vlc.{name}", () => Wait(RunAsync(run)));

    private async Task RunAsync(Func<VlcStatus?, Task<bool>> run) => await run(await _vlc.StatusAsync());

    private void Key(string name, string vlcAction) => Command(name, _ => _vlc.CommandAsync($"key&val={vlcAction}"));

    private Task<bool> Seek(string value) => _vlc.CommandAsync($"seek&val={Uri.EscapeDataString(value)}");

    private Task<bool> Rate(VlcStatus? s, int direction)
    {
        var current = s?.Rate ?? 1;
        var next = direction > 0 ? Rates.FirstOrDefault(r => r > current + 0.01, Rates[^1]) : Rates.LastOrDefault(r => r < current - 0.01, Rates[0]);
        return _vlc.CommandAsync($"rate&val={next.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>Attend la commande (pour renvoyer au téléphone l'état à jour), une seconde et demie au plus.</summary>
    private static void Wait(Task task)
    {
        try { task.Wait(TimeSpan.FromSeconds(1.5)); }
        catch (AggregateException ex) { Console.WriteLine($"Commande VLC : {ex.InnerException?.Message}"); }
    }

    // ---- État et choix de l'écran ------------------------------------------

    private static View ViewOf(VlcStatus status, string uri)
    {
        if (status.Stopped) return View.Choose;
        if (uri.StartsWith("dvd", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("bluray", StringComparison.OrdinalIgnoreCase)) return View.Disc;
        if (uri.StartsWith("cdda", StringComparison.OrdinalIgnoreCase)) return View.Audio;
        return MediaBrowser.KindOf(uri) switch
        {
            MediaKind.Audio => View.Audio,
            MediaKind.Image => View.Image,
            MediaKind.Video => View.Video,
            // Extension inconnue : on regarde les pistes (une piste vidéo → vidéo).
            _ => status.Streams.Any(s => s.Type.StartsWith("Vid", StringComparison.OrdinalIgnoreCase)) || status.Streams.Count == 0 ? View.Video : View.Audio,
        };
    }

    /// <summary>Relit l'élément en cours quand il change : adresse, place dans la liste, pochette.</summary>
    private async Task RefreshItemAsync(VlcStatus status)
    {
        if (status.PlaylistId == _itemId) return;
        _itemId = status.PlaylistId;
        var playlist = await _vlc.PlaylistAsync();
        var index = playlist.ToList().FindIndex(i => i.Id == status.PlaylistId);
        _itemUri = index >= 0 ? playlist[index].Uri : "";
        _itemIndex = index + 1;
        _itemCount = playlist.Count;

        byte[]? cover = null;
        var kind = ViewOf(status, _itemUri);
        if (kind == View.Audio && status.HasArt) cover = await _vlc.ArtAsync(status.PlaylistId);
        else if (kind == View.Image) cover = ReadImage(_itemUri);
        _cover = cover;
        _coverVersion++;
    }

    /// <summary>L'image affichée par VLC, envoyée telle quelle au téléphone (JPEG ou PNG de taille raisonnable).</summary>
    private static byte[]? ReadImage(string uri)
    {
        try
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || !u.IsFile) return null;
            var file = new FileInfo(u.LocalPath);
            var ext = file.Extension.ToLowerInvariant();
            return file.Exists && file.Length < 12 << 20 && ext is ".jpg" or ".jpeg" or ".png" ? File.ReadAllBytes(file.FullName) : null;
        }
        catch { return null; }
    }

    private async Task RefreshScreenAsync()
    {
        var status = await _vlc.StatusAsync();
        if (status is not null && !status.Stopped) await RefreshItemAsync(status);
        Show(_choosing || status is null ? View.Choose : ViewOf(status, _itemUri), force: true);
    }

    private void Show(View view, bool force = false)
    {
        if (!force && view == _shown && _hub.CurrentScreenId == App.Id) return;
        _shown = view;
        _ = _hub.ShowScreenAsync(Screen(view));
    }

    private async Task<StateValue?> ReadStateAsync()
    {
        if (_hub.CurrentScreenId != App.Id) return null; // personne ne regarde : on n'interroge pas VLC

        if (IsLaunching) return new StateValue(new { running = false, launching = true }, "launching");
        var status = await _vlc.StatusAsync();
        if (status is null || status.Stopped)
        {
            _itemId = -1;
            if (_shown != View.Choose) Show(View.Choose); // VLC fermé ou à l'arrêt : on propose d'ouvrir quelque chose
            return new StateValue(new { running = false, closed = status is null }, status is null ? "closed" : "stopped");
        }

        await RefreshItemAsync(status);
        var view = ViewOf(status, _itemUri);
        if (!_choosing && view != _shown) Show(view); // la télécommande suit ce qui est lu

        var name = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(status.FileName ?? Path.GetFileName(_itemUri)));
        var title = view == View.Audio && !string.IsNullOrWhiteSpace(status.Title) ? status.Title! : string.IsNullOrWhiteSpace(name) ? L.T("vlc.untitled") : name;
        var place = _itemCount > 1 ? L.T("vlc.place", _itemIndex, _itemCount) : null;
        string? artist, album;
        switch (view)
        {
            case View.Audio: artist = status.Artist; album = string.Join(" · ", new[] { status.Album, place }.Where(s => !string.IsNullOrEmpty(s))); break;
            case View.Image: artist = place is null ? L.T("vlc.image") : L.T("vlc.imageAt", place); album = null; break;
            case View.Disc: artist = _itemUri.StartsWith("bluray", StringComparison.OrdinalIgnoreCase) ? "Blu-ray" : "DVD"; album = status.Chapters > 0 ? L.T("vlc.chapters", status.Chapters) : null; break;
            default:
                artist = place is null ? L.T("remote.video") : L.T("vlc.videoAt", place);
                album = Math.Abs(status.Rate - 1) > 0.01 ? L.T("vlc.speed", status.Rate.ToString("0.##", CultureInfo.CurrentCulture)) : null;
                break;
        }
        var volume = (int)Math.Round(status.Volume * 100 / 256.0);
        var cover = _cover is null ? null : $"/api/image/vlc-cover?v={_coverVersion}";
        // Une image seule (durée infinie) n'a pas de barre de progression.
        var length = status.Length > 0 && status.Length < 864000 ? status.Length : 0;
        var value = new
        {
            running = true, title, artist, album, cover, volume,
            position = (long)(status.Time * 1000), duration = (long)(length * 1000), playing = status.Playing,
        };
        var anchor = status.Playing ? Math.Round((DateTime.UtcNow - TimeSpan.FromSeconds(status.Time)).Ticks / (double)TimeSpan.TicksPerSecond / 2) : status.Time;
        return new StateValue(value, $"{title}|{artist}|{album}|{status.Playing}|{length}|{volume}|{cover}|{anchor}");
    }

    /// <summary>Remarque sous les choix d'ouverture : VLC fermé, ou un autre VLC ouvert sans la télécommande.</summary>
    private async Task<StateValue?> ReadNoteAsync()
    {
        if (_hub.CurrentScreenId != App.Id || _shown != View.Choose) return null;
        var note = IsLaunching || await _vlc.StatusAsync() is not null ? ""
            : VlcClient.AnyVlcRunning() ? L.T("vlc.otherVlc")
            : "";
        return new StateValue(note, note);
    }

    // ---- Écrans -------------------------------------------------------------

    private object Screen(View view)
    {
        var back = Ui.Button("home", L.T("remote.back"), svg: "back", style: "wide");
        var playpause = Ui.Button("vlc.playpause", L.T("remote.playPause"), svg: "playpause");
        var volume = Ui.Group(L.T("remote.volume"), icon: "volume",
            Ui.Button("vlc.volume.down", L.T("remote.volumeDownOf", App.Name), icon: "−", repeat: true),
            Ui.Button("vlc.volume.up", L.T("remote.volumeUpOf", App.Name), icon: "+", repeat: true));
        var seek = Ui.Group(L.T("remote.playback"), icon: "play",
            Ui.Button("vlc.back", L.T("remote.back10"), icon: "−10", repeat: true),
            playpause,
            Ui.Button("vlc.forward", L.T("remote.forward10"), icon: "+10", repeat: true));
        var other = Ui.Button("vlc.choose", L.T("vlc.openOther"), svg: "open", style: "tool");
        var nowPlaying = Ui.NowPlaying(App.Id, seek: "vlc.seek", appName: App.Name);
        var compactNowPlaying = Ui.NowPlaying(App.Id, seek: "vlc.seek", appName: App.Name, compact: true);

        object[] items = view switch
        {
            View.Video =>
            [
                compactNowPlaying, seek,
                Ui.Row(
                    Ui.Group(L.T("vlc.jump"), icon: "next",
                        Ui.Button("vlc.back60", L.T("vlc.back60"), icon: "−1′", repeat: true),
                        Ui.Button("vlc.forward60", L.T("vlc.forward60"), icon: "+1′", repeat: true)),
                    volume),
                Ui.Row(
                    Ui.Button("vlc.audiotrack", L.T("vlc.audioTrack"), svg: "audiotrack", style: "tool"),
                    Ui.Button("vlc.subtitle", L.T("remote.captions"), svg: "captions", style: "tool"),
                    Ui.Button("vlc.fullscreen", L.T("remote.fullscreen"), svg: "fullscreen", style: "tool")),
                Ui.Row(
                    Ui.Button("vlc.speed.down", L.T("vlc.slower"), icon: "×½", style: "tool"),
                    Ui.Button("vlc.speed.up", L.T("vlc.faster"), icon: "×2", style: "tool"),
                    other),
                back,
            ],
            View.Audio =>
            [
                nowPlaying, seek,
                Ui.Row(
                    Ui.Group(L.T("remote.track"), icon: "next",
                        Ui.Button("vlc.previous", L.T("remote.previousTrack"), svg: "previous"),
                        Ui.Button("vlc.next", L.T("remote.nextTrack"), svg: "next")),
                    volume),
                Ui.Row(
                    Ui.Button("vlc.random", L.T("vlc.shuffle"), svg: "shuffle", style: "tool"),
                    Ui.Button("vlc.repeat", L.T("vlc.repeat"), svg: "repeat", style: "tool"),
                    other),
                back,
            ],
            View.Image =>
            [
                nowPlaying,
                Ui.Group(L.T("vlc.images"), icon: "image",
                    Ui.Button("vlc.previous", L.T("vlc.previousImage"), svg: "previous"),
                    Ui.Button("vlc.slideshow", L.T("vlc.slideshow", SlideSeconds), svg: "playpause"),
                    Ui.Button("vlc.next", L.T("vlc.nextImage"), svg: "next")),
                Ui.Row(
                    Ui.Button("vlc.fullscreen", L.T("remote.fullscreen"), svg: "fullscreen", style: "tool"),
                    other),
                back,
            ],
            View.Disc =>
            [
                compactNowPlaying, seek,
                Ui.DPad("vlc.nav.up", "vlc.nav.down", "vlc.nav.left", "vlc.nav.right", "vlc.nav.ok"),
                Ui.Row(
                    Ui.Group(L.T("vlc.chapter"), icon: "next",
                        Ui.Button("vlc.chapter.previous", L.T("vlc.previousChapter"), svg: "previous"),
                        Ui.Button("vlc.chapter.next", L.T("vlc.nextChapter"), svg: "next")),
                    volume),
                Ui.Row(
                    Ui.Button("vlc.menu", L.T("vlc.discMenu"), svg: "menu", style: "tool"),
                    Ui.Button("vlc.audiotrack", L.T("vlc.audioTrack"), svg: "audiotrack", style: "tool"),
                    Ui.Button("vlc.subtitle", L.T("remote.captions"), svg: "captions", style: "tool")),
                Ui.Row(
                    Ui.Button("vlc.fullscreen", L.T("remote.fullscreen"), svg: "fullscreen", style: "tool"),
                    other),
                back,
            ],
            _ =>
            [
                Ui.Label(L.T("vlc.whatToOpen"), size: "md"),
                Ui.Row(
                    Ui.Browse(App.Id, "file", "vlc.open.file", L.T("vlc.file"), svg: "file"),
                    Ui.Browse(App.Id, "folder", "vlc.open.folder", L.T("vlc.folder"), svg: "folder")),
                _itemId >= 0 || _choosing
                    ? Ui.Row(
                        Ui.Browse(App.Id, "disc", "vlc.open.disc", L.T("vlc.disc"), svg: "disc"),
                        Ui.Button("vlc.resume", L.T("vlc.resume"), svg: "play", style: "tool"))
                    : Ui.Browse(App.Id, "disc", "vlc.open.disc", L.T("vlc.disc"), svg: "disc"),
                Ui.Label("", bind: "vlcnote", size: "note"),
                Ui.Launching(App.Id, App.Name, note: ""),
                back,
            ],
        };
        return Ui.Screen(App.Id, App.Name, App.Theme(), App.Icon, items);
    }
}
