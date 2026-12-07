using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Apps;

/// <summary>Télécommande Deezer (application Deezer pour Windows, installateur classique ou Microsoft Store).</summary>
public sealed class DeezerRemote(RemoteHub hub) : MusicRemote(hub, App)
{
    public static readonly RemoteApp App = new("deezer", "Deezer", "#A238FF", "/apps/deezer.svg");

    protected override string ProcessName => "Deezer";
    protected override string OpenUri => "deezer://www.deezer.com";

    /// <summary>deezer://www.deezer.com/track/… ; si Deezer ouvre seulement la page, la lecture est relancée ensuite.</summary>
    protected override string? PlayUri(string id) =>
        DeezerSearch.IsPlayableId(id) ? $"deezer://www.deezer.com/{id.Replace(':', '/')}" : null;

    protected override Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct) => DeezerSearch.SearchAsync(query, ct);

    /// <summary>Sans morceau chargé, Deezer peut annoncer son propre nom.</summary>
    protected override bool IsPlaceholderTitle(string title) =>
        title.StartsWith("Deezer", StringComparison.OrdinalIgnoreCase) && title.Length <= 12;

    // ---- Lancer la lecture -------------------------------------------------
    // Le lien de Deezer ouvre seulement la page du titre ou de l'album, et Deezer n'apparaît dans les commandes multimédia
    // de Windows qu'après une première lecture. On appuie donc sur ses boutons violets, repérés dans sa fenêtre.

    protected override bool NeedsWindowToPlay => true;

    protected override async Task EnsurePlayingAsync(string id, NowPlaying? before, bool wasRunning)
    {
        var expected = DeezerSearch.TitleOf(id);
        var started = DateTime.UtcNow;
        var limit = TimeSpan.FromSeconds(wasRunning ? 15 : 45); // au démarrage, Deezer met du temps à se connecter
        var clicks = 0;
        await Task.Delay(TimeSpan.FromSeconds(wasRunning ? 1.5 : 4)); // le temps d'ouvrir la page (sinon on toucherait l'ancienne)

        while (DateTime.UtcNow - started < limit && clicks < 3)
        {
            try
            {
                var now = await Session.ReadAsync();
                if (IsStarted(now, before, expected)) return;

                var hwnd = DeezerWindow.Find();
                if (hwnd == IntPtr.Zero) { await Task.Delay(700); continue; }
                DeezerWindow.RestoreBehind(hwnd);
                if (DeezerWindow.FindPageButton(hwnd) is { } button)
                {
                    DeezerWindow.Click(hwnd, button.X, button.Y);
                    clicks++;
                    await Task.Delay(2000);
                    continue;
                }
            }
            catch (Exception ex) { Console.WriteLine($"Lecture Deezer : {ex.Message}"); }
            await Task.Delay(700);
        }
    }

    /// <summary>Le titre demandé joue : celui qu'on attendait, ou à défaut un autre morceau que celui d'avant (album).</summary>
    private static bool IsStarted(NowPlaying? now, NowPlaying? before, string? expected)
    {
        if (now is not { Playing: true }) return false;
        if (expected is not null) return now.Title.StartsWith(expected, StringComparison.OrdinalIgnoreCase) || expected.StartsWith(now.Title, StringComparison.OrdinalIgnoreCase);
        return before is not { Playing: true } || now.Title != before.Title || now.Artist != before.Artist;
    }

    /// <summary>Tant que Deezer n'a rien joué, il n'est pas dans les commandes de Windows : on appuie sur le rond violet de sa barre de lecture.</summary>
    protected override async Task<bool> PlayPauseWithoutSessionAsync()
    {
        var hwnd = DeezerWindow.Find();
        if (hwnd == IntPtr.Zero) return false;
        var wasMinimized = DeezerWindow.RestoreBehind(hwnd);
        try
        {
            if (wasMinimized) await Task.Delay(400); // le temps qu'elle se redessine
            if (DeezerWindow.FindPlayerButton(hwnd) is not { } button) return false;
            DeezerWindow.Click(hwnd, button.X, button.Y);
            return true;
        }
        finally
        {
            if (wasMinimized) { await Task.Delay(300); DeezerWindow.Minimize(hwnd); }
        }
    }

    // ---- Volume : celui de Deezer --------------------------------------------
    // Le mélangeur de Windows ne fait que baisser ce qui sort de Deezer : avec le volume de Deezer à 0 (ou bas),
    // monter le mélangeur ne change rien. On règle donc la glissière de volume de Deezer lui-même.

    private int? _volume;          // dernier volume réglé ou lu dans Deezer
    private const int VolumeStep = 5;

    // Un réglage prend près d'une seconde (capture, bulle, clic) alors que le téléphone répète l'appui toutes les 0,12 s
    // quand on reste appuyé : les appuis s'additionnent et une seule tâche les applique d'un coup, au lieu de s'empiler
    // (sinon le volume continuerait de monter longtemps après avoir relâché).
    private readonly object _volumeGate = new();
    private int _pendingVolume;    // somme des appuis pas encore appliqués
    private bool _applyingVolume;

    protected override int? ChangeVolume(int delta)
    {
        lock (_volumeGate)
        {
            _pendingVolume = Math.Clamp(_pendingVolume + Math.Sign(delta) * VolumeStep, -100, 100);
            if (!_applyingVolume)
            {
                _applyingVolume = true;
                _ = Task.Run(ApplyPendingVolume);
            }
            return _volume is { } v ? Math.Clamp(v + _pendingVolume, 0, 100) : null; // ce que le volume va devenir
        }
    }

    private void ApplyPendingVolume()
    {
        while (true)
        {
            int delta;
            lock (_volumeGate)
            {
                delta = _pendingVolume;
                _pendingVolume = 0;
                if (delta == 0) { _applyingVolume = false; return; }
            }
            try { ApplyDeezerVolume(delta); }
            catch (Exception ex) { Console.WriteLine($"Volume Deezer : {ex.Message}"); }
        }
    }

    private void ApplyDeezerVolume(int delta)
    {
        var hwnd = DeezerWindow.Find();
        if (hwnd == IntPtr.Zero) return;
        var wasMinimized = DeezerWindow.RestoreBehind(hwnd);
        try
        {
            if (wasMinimized) Thread.Sleep(400); // le temps qu'elle se redessine
            // La lecture de la glissière est au point près : on repart du dernier volume réglé s'il correspond (sinon les appuis dérivent).
            var level = DeezerWindow.ChangeVolume(hwnd, read => (_volume is { } last && Math.Abs(last - read) <= 3 ? last : read) + delta);
            if (level is not null) _volume = level;
        }
        finally
        {
            if (wasMinimized) { Thread.Sleep(300); DeezerWindow.Minimize(hwnd); }
        }
    }

    protected override int? ReadVolume() => _volume;

    /// <summary>Installé : installateur classique (%LOCALAPPDATA%\Programs\deezer-desktop), ou lien deezer:// enregistré (Microsoft Store).</summary>
    public static bool IsInstalled() =>
        Installation.HasFile(@"%LOCALAPPDATA%\Programs\deezer-desktop\Deezer.exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps\Deezer.exe")
        || Installation.HasProtocol("deezer");
}
