using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using PcRemote.Desktop.Audio;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.WindowSwitcher;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Télécommande TIDAL. TIDAL reste toujours en arrière-plan (on peut jouer à un jeu en même temps) :
/// lecture, morceaux, position et pochette passent par les commandes multimédia de Windows,
/// le volume par le mélangeur de Windows (celui de TIDAL seulement). Seul le lancement d'un titre ou d'un album
/// passe par un lien tidal:// ; TIDAL se met alors devant, et on rend aussitôt la main à la fenêtre d'avant.
/// </summary>
public sealed class TidalRemote
{
    public static readonly RemoteApp App = new("tidal", "TIDAL", "#33FFEE", "/apps/tidal.svg");
    private const string CoverImage = "tidal-cover";
    private const int VolumeStep = 4;
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(10);

    private readonly RemoteHub _hub;
    private readonly MediaSession _media = new(IsTidalSession);

    /// <summary>Une action vient d'être envoyée à TIDAL : le PC l'affiche à l'écran.</summary>
    public event Action<ActionFeedback>? ActionDone;

    public TidalRemote(RemoteHub hub)
    {
        _hub = hub;
        hub.Register(App.OpenAction, Open);
        hub.Register($"{App.Id}.launch", LaunchIfClosed);
        // Un téléphone se (re)connecte sur la télécommande TIDAL alors que TIDAL est fermé : on l'ouvre.
        var clients = 0;
        hub.ClientsChanged += count =>
        {
            if (count > clients && hub.CurrentScreenId == App.Id) LaunchIfClosed();
            clients = count;
        };

        Media("playpause", new("playpause", "Lecture / pause"), _media.PlayPauseAsync);
        Media("next", new("next", "Morceau suivant"), _media.NextAsync);
        Media("previous", new("previous", "Morceau précédent"), _media.PreviousAsync);
        Media("back", new(null, "secondes", Text: "−10"), () => _media.SeekByAsync(-SeekStep));
        Media("forward", new(null, "secondes", Text: "+10"), () => _media.SeekByAsync(SeekStep));
        hub.Register($"{App.Id}.seek", value =>
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0 && seconds < 86400)
                Wait(_media.SeekToAsync(TimeSpan.FromSeconds(seconds)));
        });
        hub.Register($"{App.Id}.volume.up", () => Volume(+VolumeStep));
        hub.Register($"{App.Id}.volume.down", () => Volume(-VolumeStep));

        // Recherche faite par le PC ; le titre ou l'album touché est lancé dans TIDAL.
        hub.RegisterSearch(App.Id, async (query, ct) => await TidalSearch.SearchAsync(query, ct));
        hub.Register($"{App.Id}.play", Play);

        // Morceau en cours, suivi par le téléphone tant qu'il affiche la télécommande TIDAL.
        hub.RegisterState(App.Id, ReadStateAsync);
        hub.RegisterImage(CoverImage, () => _media.Cover);
    }

    private static bool IsTidalSession(string appId) => appId.Contains("TIDAL", StringComparison.OrdinalIgnoreCase);
    private static bool IsTidalProcess(string name) => name.StartsWith("TIDAL", StringComparison.OrdinalIgnoreCase);

    private void Open()
    {
        _ = _hub.ShowScreenAsync(Screen());
        LaunchIfClosed();
    }

    // ---- Ouverture de TIDAL ----------------------------------------------------

    private static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(45);
    private DateTime? _launchStarted; // TIDAL en cours d'ouverture (le téléphone affiche un écran de chargement)

    private static bool IsRunning() => TidalProcesses(p => true);
    private static bool HasWindow() => TidalProcesses(p => p.MainWindowHandle != IntPtr.Zero);

    private static bool TidalProcesses(Func<Process, bool> test)
    {
        var processes = Process.GetProcessesByName("TIDAL");
        try { return processes.Any(test); }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    /// <summary>TIDAL fermé sur le PC alors que le téléphone affiche sa télécommande : on l'ouvre, sans le laisser passer devant.</summary>
    private void LaunchIfClosed()
    {
        if (IsLaunching || IsRunning()) return;
        _ = LaunchInBackgroundAsync("tidal://", wasRunning: false, ensurePlaying: false);
    }

    private bool IsLaunching => _launchStarted is { } start && DateTime.UtcNow - start < LaunchTimeout;

    /// <summary>
    /// TIDAL est prêt quand il annonce un vrai morceau aux commandes multimédia de Windows, ou quelques secondes
    /// après l'apparition de sa fenêtre (il ne s'y annonce parfois qu'à la première lecture).
    /// </summary>
    private static bool IsReady(NowPlaying? now, DateTime start) =>
        IsTrack(now) || (HasWindow() && DateTime.UtcNow - start > TimeSpan.FromSeconds(15));

    /// <summary>Pendant son chargement, TIDAL annonce l'adresse de sa page (« desktop.tidal.com// ») au lieu d'un morceau.</summary>
    private static bool IsTrack([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] NowPlaying? now) =>
        now is not null && now.Title.Length > 0 && !now.Title.Contains("tidal.com", StringComparison.OrdinalIgnoreCase);

    private void Media(string name, ActionFeedback feedback, Func<Task> run) => _hub.Register($"{App.Id}.{name}", () =>
    {
        Wait(run());
        ActionDone?.Invoke(feedback with { Color = App.Color });
    });

    private void Volume(int delta)
    {
        var volume = AppVolume.Change(IsTidalProcess, delta);
        if (volume is not null) ActionDone?.Invoke(new ActionFeedback(null, "Volume TIDAL", Text: volume.Value.ToString(CultureInfo.InvariantCulture), Color: App.Color));
    }

    private void Play(string? id)
    {
        if (id is null || !TidalSearch.IsPlayableId(id)) return; // on n'ouvre jamais une adresse venue d'ailleurs
        var (kind, number) = (id[..id.IndexOf(':')], id[(id.IndexOf(':') + 1)..]);
        var running = Process.GetProcesses().Any(p => { using (p) return IsTidalProcess(p.ProcessName); });
        _ = LaunchInBackgroundAsync($"tidal://{kind}/{number}?play=true", running, ensurePlaying: true);
        ActionDone?.Invoke(new ActionFeedback("play", kind == "album" ? "Album lancé" : "Titre lancé", Color: App.Color));
    }

    /// <summary>
    /// Ouvre un lien tidal:// puis remet TIDAL derrière : la fenêtre qui était devant (ex. un jeu) reprend le premier plan,
    /// et TIDAL retourne dans la barre des tâches s'il y était réduit.
    /// </summary>
    private async Task LaunchInBackgroundAsync(string url, bool wasRunning, bool ensurePlaying)
    {
        var previous = WindowList.Foreground;
        if (previous != IntPtr.Zero && WindowList.ProcessName(previous) is { } name && IsTidalProcess(name)) previous = IntPtr.Zero; // déjà sur TIDAL : rien à rendre
        if (!wasRunning) _launchStarted = DateTime.UtcNow;
        var tidalWasHidden = !TidalWindows().Any(h => IsWindowVisible(h) && !IsIconic(h)); // réduit, dans la zone de notification ou fermé

        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Console.WriteLine($"Impossible d'ouvrir TIDAL : {ex.Message}"); return; }

        if (previous != IntPtr.Zero)
        {
            // TIDAL passe devant un peu après l'ouverture du lien (beaucoup plus tard s'il démarre) : on surveille un moment.
            var watch = Stopwatch.StartNew();
            var limit = TimeSpan.FromSeconds(wasRunning ? 4 : 25);
            var pushedBack = false;
            while (watch.Elapsed < limit)
            {
                await Task.Delay(80);
                var fg = WindowList.Foreground;
                if (fg == IntPtr.Zero || fg == previous || WindowList.ProcessName(fg) is not { } n || !IsTidalProcess(n)) continue;

                if (tidalWasHidden) ShowWindow(fg, SW_SHOWMINNOACTIVE);
                else SetWindowPos(fg, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                if (IsWindow(previous)) WindowList.Activate(previous);
                if (!pushedBack) { pushedBack = true; limit = watch.Elapsed + TimeSpan.FromSeconds(1.5); } // TIDAL peut repasser devant une fois
            }
        }

        if (!ensurePlaying) return;
        // Le lien lance la lecture ; si TIDAL s'est contenté d'ouvrir la page, on appuie sur lecture.
        for (var i = 0; i < 2; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(wasRunning ? 2.5 : 6));
            try
            {
                if (await _media.ReadAsync() is { Playing: true }) return;
                await _media.PlayAsync();
            }
            catch (Exception ex) { Console.WriteLine($"Lecture TIDAL : {ex.Message}"); }
        }
    }

    private static List<IntPtr> TidalWindows() =>
        WindowList.Get(max: 60, withIcons: false)
            .Where(w => WindowList.ProcessName(w.Handle) is { } n && IsTidalProcess(n))
            .Select(w => w.Handle).ToList();

    private async Task<StateValue?> ReadStateAsync()
    {
        if (_hub.CurrentScreenId != App.Id) return null; // personne ne regarde : on n'interroge pas Windows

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

        var volume = AppVolume.Get(IsTidalProcess);
        var cover = _media.Cover is null ? null : $"/api/image/{CoverImage}?v={_media.CoverVersion}";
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
        catch (AggregateException ex) { Console.WriteLine($"Commande TIDAL : {ex.InnerException?.Message}"); }
    }

    public static object Screen() => Ui.Screen(
        id: App.Id,
        title: App.Name,
        theme: App.Theme(),
        icon: App.Icon,
        Ui.Search(App.Id, $"{App.Id}.play", "Rechercher sur TIDAL"),
        Ui.NowPlaying(App.Id, seek: $"{App.Id}.seek", launch: $"{App.Id}.launch", appName: App.Name),
        Ui.Group("Lecture", icon: "play",
            Ui.Button($"{App.Id}.back", "Reculer de 10 s", icon: "−10", repeat: true),
            Ui.Button($"{App.Id}.playpause", "Lecture / pause", svg: "playpause"),
            Ui.Button($"{App.Id}.forward", "Avancer de 10 s", icon: "+10", repeat: true)),
        Ui.Row(
            Ui.Group("Morceau", icon: "next",
                Ui.Button($"{App.Id}.previous", "Morceau précédent", svg: "previous"),
                Ui.Button($"{App.Id}.next", "Morceau suivant", svg: "next")),
            Ui.Group("Volume", icon: "volume",
                Ui.Button($"{App.Id}.volume.down", "Baisser le volume de TIDAL", icon: "−", repeat: true),
                Ui.Button($"{App.Id}.volume.up", "Monter le volume de TIDAL", icon: "+", repeat: true))),
        Ui.Button("home", "Retour", svg: "back", style: "wide"));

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
