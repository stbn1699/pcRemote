using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using PcRemote.Desktop.Audio;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.WindowSwitcher;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Télécommande d'une application de musique installée sur le PC (TIDAL, Spotify...). L'application reste toujours
/// en arrière-plan (on peut jouer à un jeu en même temps) : lecture, morceaux, position et pochette passent par
/// les commandes multimédia de Windows, le volume par le mélangeur de Windows (celui de l'application seulement).
/// Seuls l'ouverture de l'application et le lancement d'un titre passent par un lien (tidal://, spotify:...) ;
/// l'application se met alors devant, et on rend aussitôt la main à la fenêtre d'avant.
/// </summary>
public abstract class MusicRemote
{
    private const int VolumeStep = 4;
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(10);

    private readonly RemoteHub _hub;
    private readonly MediaSession _media;
    private readonly RemoteApp _app;
    private readonly string _coverImage;

    /// <summary>Une action vient d'être envoyée à l'application : le PC l'affiche à l'écran.</summary>
    public event Action<ActionFeedback>? ActionDone;

    /// <summary>Nom du programme principal, sans .exe (ex. "TIDAL", "Spotify").</summary>
    protected abstract string ProcessName { get; }

    /// <summary>Lien qui ouvre l'application (ex. "tidal://").</summary>
    protected abstract string OpenUri { get; }

    /// <summary>Lien qui lance un résultat de recherche ("track:123"...), ou null si l'identifiant n'est pas valide.</summary>
    protected abstract string? PlayUri(string id);

    /// <summary>Recherche de titres et d'albums.</summary>
    protected abstract Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct);

    /// <summary>Titre annoncé par l'application alors qu'aucun morceau n'est chargé (ex. l'adresse de sa page).</summary>
    protected virtual bool IsPlaceholderTitle(string title) => false;

    /// <summary>Session des commandes multimédia de Windows qui appartient à l'application.</summary>
    protected virtual bool IsSession(string appId) => appId.Contains(ProcessName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// La fenêtre de l'application doit rester ouverte (derrière les autres) après un lien, au lieu de retourner dans la barre
    /// des tâches : il faut pouvoir lire sa page pour lancer la lecture (Deezer). Elle y retourne une fois la lecture lancée.
    /// </summary>
    protected virtual bool NeedsWindowToPlay => false;

    /// <summary>
    /// Lecture / pause quand l'application n'est pas encore dans les commandes multimédia de Windows (Deezer ne s'y
    /// annonce qu'à la première lecture). Retourne false si rien n'a pu être fait.
    /// </summary>
    protected virtual Task<bool> PlayPauseWithoutSessionAsync() => Task.FromResult(false);

    /// <summary>
    /// Change le volume de <paramref name="delta"/> points et retourne le nouveau volume (0-100), ou null si impossible.
    /// Par défaut, le volume de l'application dans le mélangeur de Windows.
    /// </summary>
    protected virtual int? ChangeVolume(int delta) => AppVolume.Change(IsAppProcess, delta);

    /// <summary>Volume actuel (0-100) affiché sur le téléphone, ou null s'il est inconnu.</summary>
    protected virtual int? ReadVolume() => AppVolume.Get(IsAppProcess);

    /// <summary>Commandes multimédia de Windows pour cette application.</summary>
    protected MediaSession Session => _media;

    /// <summary>Programmes de l'application (le son de TIDAL vient de « TIDALPlayer »).</summary>
    protected bool IsAppProcess(string name) => name.StartsWith(ProcessName, StringComparison.OrdinalIgnoreCase);

    protected MusicRemote(RemoteHub hub, RemoteApp app)
    {
        _hub = hub;
        _app = app;
        _coverImage = $"{app.Id}-cover";
        _media = new MediaSession(id => IsSession(id));
        hub.Register(_app.OpenAction, Open);
        hub.Register($"{_app.Id}.launch", LaunchIfClosed);
        // Un téléphone se (re)connecte sur la télécommande alors que l'application est fermée : on l'ouvre.
        var clients = 0;
        hub.ClientsChanged += count =>
        {
            if (count > clients && hub.CurrentScreenId == _app.Id) LaunchIfClosed();
            clients = count;
        };

        Media("playpause", new("playpause", L.T("remote.playPause")), async () =>
        {
            if (!await _media.IsRunningAsync() && IsRunning() && await PlayPauseWithoutSessionAsync()) return;
            await _media.PlayPauseAsync();
        });
        Media("next", new("next", L.T("remote.nextTrack")), _media.NextAsync);
        Media("previous", new("previous", L.T("remote.previousTrack")), _media.PreviousAsync);
        Media("back", new(null, L.T("osd.seconds"), Text: "−10"), () => _media.SeekByAsync(-SeekStep));
        Media("forward", new(null, L.T("osd.seconds"), Text: "+10"), () => _media.SeekByAsync(SeekStep));
        hub.Register($"{_app.Id}.seek", value =>
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0 && seconds < 86400)
                Wait(_media.SeekToAsync(TimeSpan.FromSeconds(seconds)));
        });
        hub.Register($"{_app.Id}.volume.up", () => Volume(+VolumeStep));
        hub.Register($"{_app.Id}.volume.down", () => Volume(-VolumeStep));

        // Recherche faite par le PC ; le titre ou l'album touché est lancé dans l'application.
        hub.RegisterSearch(_app.Id, async (query, ct) => await SearchAsync(query, ct));
        hub.Register($"{_app.Id}.play", Play);

        // Morceau en cours, suivi par le téléphone tant qu'il affiche la télécommande.
        hub.RegisterState(_app.Id, ReadStateAsync);
        hub.RegisterImage(_coverImage, () => _media.Cover);
    }

    private void Open()
    {
        _ = _hub.ShowScreenAsync(Screen());
        LaunchIfClosed();
    }

    // ---- Ouverture de l'application ----------------------------------------------

    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(45);
    private DateTime? _launchStarted; // application en cours d'ouverture (le téléphone affiche un écran de chargement)

    private bool IsRunning() => AppProcesses(p => true);
    private bool HasWindow() => AppProcesses(p => p.MainWindowHandle != IntPtr.Zero);

    private bool AppProcesses(Func<Process, bool> test)
    {
        var processes = Process.GetProcessesByName(ProcessName);
        try { return processes.Any(test); }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    /// <summary>Application fermée sur le PC alors que le téléphone affiche sa télécommande : on l'ouvre, sans la laisser passer devant.</summary>
    private void LaunchIfClosed()
    {
        if (IsLaunching || IsRunning()) return;
        _ = LaunchInBackgroundAsync(OpenUri, wasRunning: false, ensurePlaying: false);
    }

    private bool IsLaunching => _launchStarted is { } start && DateTime.UtcNow - start < LaunchTimeout;

    /// <summary>
    /// L'application est prête quand elle annonce un vrai morceau aux commandes multimédia de Windows, ou quelques secondes
    /// après l'apparition de sa fenêtre (elle ne s'y annonce parfois qu'à la première lecture).
    /// </summary>
    private bool IsReady(NowPlaying? now, DateTime start) =>
        IsTrack(now) || (HasWindow() && DateTime.UtcNow - start > TimeSpan.FromSeconds(15));

    private bool IsTrack([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] NowPlaying? now) =>
        now is not null && now.Title.Length > 0 && !IsPlaceholderTitle(now.Title);

    private void Media(string name, ActionFeedback feedback, Func<Task> run) => _hub.Register($"{_app.Id}.{name}", () =>
    {
        Wait(run());
        ActionDone?.Invoke(feedback with { Color = _app.Color });
    });

    private void Volume(int delta)
    {
        var volume = ChangeVolume(delta);
        if (volume is not null) ActionDone?.Invoke(new ActionFeedback(null, L.T("osd.volumeOf", _app.Name), Text: volume.Value.ToString(CultureInfo.InvariantCulture), Color: _app.Color));
    }

    private void Play(string? id)
    {
        if (id is null || PlayUri(id) is not { } uri) return; // on n'ouvre jamais une adresse venue d'ailleurs
        _ = LaunchInBackgroundAsync(uri, IsRunning(), ensurePlaying: true, id);
        ActionDone?.Invoke(new ActionFeedback("play", L.T(id.StartsWith("album:") ? "osd.albumStarted" : "osd.trackStarted"), Color: _app.Color));
    }

    /// <summary>
    /// Ouvre un lien de l'application puis la remet derrière : la fenêtre qui était devant (ex. un jeu) reprend le premier plan,
    /// et l'application retourne dans la barre des tâches si elle y était réduite.
    /// </summary>
    private async Task LaunchInBackgroundAsync(string url, bool wasRunning, bool ensurePlaying, string? id = null)
    {
        var previous = WindowList.Foreground;
        if (previous != IntPtr.Zero && WindowList.ProcessName(previous) is { } name && IsAppProcess(name)) previous = IntPtr.Zero; // déjà sur l'application : rien à rendre
        if (!wasRunning) _launchStarted = DateTime.UtcNow;
        var wasHidden = !AppWindows().Any(h => IsWindowVisible(h) && !IsIconic(h)); // réduit, dans la zone de notification ou fermé

        var before = ensurePlaying ? await _media.ReadAsync() : null; // morceau en cours avant le lien

        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Console.WriteLine($"Impossible d'ouvrir {_app.Name} : {ex.Message}"); return; }

        if (previous != IntPtr.Zero)
        {
            // L'application passe devant un peu après l'ouverture du lien (beaucoup plus tard si elle démarre) : on surveille un moment.
            var watch = Stopwatch.StartNew();
            var limit = TimeSpan.FromSeconds(wasRunning ? 4 : 25);
            var pushedBack = false;
            while (watch.Elapsed < limit)
            {
                await Task.Delay(80);
                var fg = WindowList.Foreground;
                if (fg == IntPtr.Zero || fg == previous || WindowList.ProcessName(fg) is not { } n || !IsAppProcess(n)) continue;

                if (wasHidden && !NeedsWindowToPlay) ShowWindow(fg, SW_SHOWMINNOACTIVE);
                else SetWindowPos(fg, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                if (IsWindow(previous)) WindowList.Activate(previous);
                if (!pushedBack) { pushedBack = true; limit = watch.Elapsed + TimeSpan.FromSeconds(1.5); } // elle peut repasser devant une fois
            }
        }

        if (!ensurePlaying) return;
        await EnsurePlayingAsync(id!, before, wasRunning);

        // Fenêtre gardée ouverte pour lancer la lecture : elle retourne dans la barre des tâches, sauf si on est passé dessus.
        if (wasHidden && NeedsWindowToPlay)
            foreach (var h in AppWindows())
                if (h != WindowList.Foreground && IsWindowVisible(h) && !IsIconic(h)) ShowWindow(h, SW_SHOWMINNOACTIVE);
    }

    /// <summary>Après le lien d'un titre ou d'un album : s'assure que la lecture démarre.</summary>
    /// <param name="id">Titre ou album lancé ("track:123"...).</param>
    /// <param name="before">Morceau en cours avant le lien.</param>
    protected virtual async Task EnsurePlayingAsync(string id, NowPlaying? before, bool wasRunning)
    {
        // Le lien lance la lecture ; si l'application a chargé le morceau sans le jouer, on appuie sur lecture.
        // (Si c'est encore l'ancien morceau, on n'y touche pas : lecture le relancerait, lui.)
        for (var i = 0; i < 2; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(wasRunning ? 2.5 : 6));
            try
            {
                var now = await _media.ReadAsync();
                if (now is null || now.Playing || (now.Title == before?.Title && now.Artist == before?.Artist)) continue;
                await _media.PlayAsync();
                return;
            }
            catch (Exception ex) { Console.WriteLine($"Lecture {_app.Name} : {ex.Message}"); }
        }
    }

    private List<IntPtr> AppWindows() =>
        WindowList.Get(max: 60, withIcons: false)
            .Where(w => WindowList.ProcessName(w.Handle) is { } n && IsAppProcess(n))
            .Select(w => w.Handle).ToList();

    private async Task<StateValue?> ReadStateAsync()
    {
        if (_hub.CurrentScreenId != _app.Id) return null; // personne ne regarde : on n'interroge pas Windows

        var now = await _media.ReadAsync();
        if (IsLaunching)
        {
            if (!IsReady(now, _launchStarted!.Value)) return new StateValue(new { running = false, launching = true }, "launching");
            _launchStarted = null;
        }
        else _launchStarted = null;

        if (!IsTrack(now))
        {
            var closed = !IsRunning();
            return new StateValue(new { running = false, closed }, closed ? "closed" : "off");
        }

        var volume = ReadVolume();
        var cover = _media.Cover is null ? null : $"/api/image/{_coverImage}?v={_media.CoverVersion}";
        var value = new
        {
            running = true,
            title = now.Title,
            artist = now.Artist,
            album = now.Album,
            position = (long)now.Position.TotalMilliseconds,
            duration = (long)now.Duration.TotalMilliseconds,
            playing = now.Playing,
            volume,
            cover,
        };
        // Pendant la lecture la position avance d'elle-même (le téléphone l'anime) : seul un saut doit provoquer un envoi.
        var anchor = now.Playing ? Math.Round((DateTime.UtcNow - now.Position).Ticks / (double)TimeSpan.TicksPerSecond / 2) : Math.Round(now.Position.TotalSeconds);
        return new StateValue(value, $"{now.Title}|{now.Artist}|{now.Album}|{now.Playing}|{(long)now.Duration.TotalSeconds}|{volume}|{cover}|{anchor}");
    }

    /// <summary>Attend la fin d'une commande (pour renvoyer au téléphone l'état à jour), sans bloquer plus d'une seconde et demie.</summary>
    private static void Wait(Task task)
    {
        try { task.Wait(TimeSpan.FromSeconds(1.5)); }
        catch (AggregateException ex) { Console.WriteLine($"Commande multimédia : {ex.InnerException?.Message}"); }
    }

    private object Screen() => Ui.Screen(
        id: _app.Id,
        title: _app.Name,
        theme: _app.Theme(),
        icon: _app.Icon,
        Ui.Search(_app.Id, $"{_app.Id}.play", L.T("remote.searchOn", _app.Name)),
        Ui.NowPlaying(_app.Id, seek: $"{_app.Id}.seek", launch: $"{_app.Id}.launch", appName: _app.Name),
        Ui.Group(L.T("remote.playback"), icon: "play",
            Ui.Button($"{_app.Id}.back", L.T("remote.back10"), icon: "−10", repeat: true),
            Ui.Button($"{_app.Id}.playpause", L.T("remote.playPause"), svg: "playpause"),
            Ui.Button($"{_app.Id}.forward", L.T("remote.forward10"), icon: "+10", repeat: true)),
        Ui.Row(
            Ui.Group(L.T("remote.track"), icon: "next",
                Ui.Button($"{_app.Id}.previous", L.T("remote.previousTrack"), svg: "previous"),
                Ui.Button($"{_app.Id}.next", L.T("remote.nextTrack"), svg: "next")),
            Ui.Group(L.T("remote.volume"), icon: "volume",
                Ui.Button($"{_app.Id}.volume.down", L.T("remote.volumeDownOf", _app.Name), icon: "−", repeat: true),
                Ui.Button($"{_app.Id}.volume.up", L.T("remote.volumeUpOf", _app.Name), icon: "+", repeat: true))),
        Ui.Button("home", L.T("remote.back"), svg: "back", style: "wide"));

    // ---- Fenêtres ----------------------------------------------------------

    private const int SW_SHOWMINNOACTIVE = 7;
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
}
