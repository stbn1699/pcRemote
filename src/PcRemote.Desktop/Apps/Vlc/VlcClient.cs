using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using PcRemote.Desktop.WindowSwitcher;

namespace PcRemote.Desktop.Apps.Vlc;

/// <summary>État de VLC lu dans son interface web (/requests/status.json).</summary>
/// <param name="State">"playing", "paused" ou "stopped".</param>
/// <param name="Volume">Volume de VLC, 256 = 100 %.</param>
/// <param name="Streams">Pistes du média : type ("Vidéo", "Audio", "Sous-titres"... selon la langue de VLC) et description.</param>
public sealed record VlcStatus(string State, int PlaylistId, double Time, double Length, int Volume, bool Fullscreen,
                               bool Random, bool Loop, bool Repeat, double Rate, string? FileName, string? Title, string? Artist,
                               string? Album, bool HasArt, int Chapters, IReadOnlyList<(int Id, string Type, string? Language)> Streams)
{
    public bool Playing => State == "playing";
    public bool Stopped => State == "stopped" || PlaylistId < 0;
}

/// <summary>Élément de la liste de lecture de VLC.</summary>
public sealed record VlcItem(int Id, string Name, string Uri);

/// <summary>
/// Pilotage de VLC par son interface web (module Lua « http » fourni avec VLC). PC Remote lance VLC lui-même avec
/// cette interface activée, accessible seulement depuis ce PC et protégée par un mot de passe : les réglages de VLC
/// ne sont pas modifiés. Les commandes passent sans mettre VLC au premier plan.
/// </summary>
public sealed class VlcClient(Func<string> secret, int port)
{
    // Connexion courte : sur 127.0.0.1, VLC répond tout de suite ; un port fermé, lui, met ~2 s à échouer sous Windows.
    private readonly HttpClient _http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromMilliseconds(500) })
    {
        Timeout = TimeSpan.FromSeconds(3),
    };

    public int Port => port;

    /// <summary>Mot de passe de l'interface web, tiré de la clé d'appairage (secret, et stable d'un lancement à l'autre).</summary>
    public string Password => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("vlc-http|" + secret())))[..24].ToLowerInvariant();

    // ---- Installation et lancement ------------------------------------------

    /// <summary>Chemin de vlc.exe, ou null si VLC n'est pas installé.</summary>
    public static string? ExePath()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            try
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey(@"SOFTWARE\VideoLAN\VLC");
                if (key?.GetValue(null) is string exe && File.Exists(exe)) return exe;
                if (key?.GetValue("InstallDir") is string dir && File.Exists(Path.Combine(dir, "vlc.exe"))) return Path.Combine(dir, "vlc.exe");
            }
            catch { }
        foreach (var dir in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var exe = Path.Combine(Environment.GetFolderPath(dir), "VideoLAN", "VLC", "vlc.exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    public static bool IsInstalled() => ExePath() is not null;

    /// <summary>Ouvre une fenêtre VLC avec l'interface web (une nouvelle, même si un autre VLC est déjà ouvert).</summary>
    public bool Launch()
    {
        if (ExePath() is not { } exe) return false;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var arg in new[] { "--extraintf=http", "--http-host=127.0.0.1", $"--http-port={port}", $"--http-password={Password}",
                                    "--no-one-instance", "--no-qt-privacy-ask" })
            start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start);
            _launchedPid = process?.Id;
            return true;
        }
        catch (Exception ex) { Console.WriteLine($"Impossible d'ouvrir VLC : {ex.Message}"); return false; }
    }

    private int? _launchedPid;

    /// <summary>
    /// Met la fenêtre de VLC au premier plan : celle du VLC ouvert par la télécommande s'il est connu,
    /// sinon la première fenêtre VLC trouvée (VLC ouvert lors d'une session précédente de PC Remote).
    /// </summary>
    public bool BringToFront() => Activate(VlcWindows().OrderByDescending(h => WindowList.ProcessId(h) == _launchedPid).FirstOrDefault());

    /// <summary>
    /// Attend la fenêtre du VLC qu'on vient d'ouvrir et la met au premier plan : lancé par PC Remote, qui tourne
    /// en arrière-plan, VLC s'ouvrirait sinon derrière la fenêtre active. Retourne false si elle n'est pas apparue à temps.
    /// </summary>
    public async Task<bool> BringLaunchedToFrontAsync(TimeSpan timeout)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < timeout)
        {
            if (Activate(VlcWindows().FirstOrDefault(h => WindowList.ProcessId(h) == _launchedPid))) return true;
            await Task.Delay(150);
        }
        return false;
    }

    private static bool Activate(IntPtr window) =>
        window != IntPtr.Zero && (window == WindowList.Foreground || WindowList.Activate(window));

    private static IEnumerable<IntPtr> VlcWindows() =>
        WindowList.Get(max: 60, withIcons: false)
            .Where(w => string.Equals(WindowList.ProcessName(w.Handle), "vlc", StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Handle);

    /// <summary>Un VLC est ouvert, avec ou sans notre interface web.</summary>
    public static bool AnyVlcRunning()
    {
        var processes = Process.GetProcessesByName("vlc");
        try { return processes.Length > 0; }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    // ---- Interface web ------------------------------------------------------

    /// <summary>État de VLC, ou null si notre VLC ne répond pas (fermé, ou ouvert sans l'interface web).</summary>
    public async Task<VlcStatus?> StatusAsync(string? command = null, CancellationToken ct = default)
    {
        if (!AnyVlcRunning()) return null; // VLC fermé : inutile d'attendre la connexion
        using var doc = await GetJsonAsync("/requests/status.json" + (command is null ? "" : "?command=" + command), ct);
        return doc is null ? null : ParseStatus(doc.RootElement);
    }

    /// <summary>Envoie une commande (ex. "pl_pause", "seek&amp;val=%2B10s"). Les valeurs doivent déjà être encodées.</summary>
    public async Task<bool> CommandAsync(string command, CancellationToken ct = default) =>
        await StatusAsync(command, ct) is not null;

    /// <summary>Liste de lecture (éléments dans l'ordre).</summary>
    public async Task<IReadOnlyList<VlcItem>> PlaylistAsync(CancellationToken ct = default)
    {
        using var doc = await GetJsonAsync("/requests/playlist.json", ct);
        var items = new List<VlcItem>();
        // Racine : [0] la liste de lecture, [1] la médiathèque.
        if (doc is not null && doc.RootElement.TryGetProperty("children", out var roots) && roots.ValueKind == JsonValueKind.Array
            && roots.GetArrayLength() > 0)
            Collect(roots[0], items);
        return items;

        static void Collect(JsonElement node, List<VlcItem> items)
        {
            if (Str(node, "type") == "leaf" && int.TryParse(Str(node, "id"), out var id))
                items.Add(new VlcItem(id, Str(node, "name") ?? "", Str(node, "uri") ?? ""));
            if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
                foreach (var child in children.EnumerateArray()) Collect(child, items);
        }
    }

    /// <summary>Pochette de l'élément en cours (fichiers audio), ou null.</summary>
    public async Task<byte[]?> ArtAsync(int playlistId, CancellationToken ct = default)
    {
        try
        {
            using var request = Request($"/art?item={playlistId}");
            using var response = await _http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync(ct) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return null; }
    }

    private HttpRequestMessage Request(string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + Password)));
        return request;
    }

    private async Task<JsonDocument?> GetJsonAsync(string path, CancellationToken ct)
    {
        try
        {
            using var request = Request(path);
            using var response = await _http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null; // 401 : un VLC (ou autre chose) d'un autre mot de passe sur ce port
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private static VlcStatus ParseStatus(JsonElement e)
    {
        string? fileName = null, title = null, artist = null, album = null;
        var hasArt = false;
        var chapters = 0;
        var streams = new List<(int, string, string?)>();
        if (e.TryGetProperty("information", out var info) && info.ValueKind == JsonValueKind.Object)
        {
            if (info.TryGetProperty("chapters", out var ch) && ch.ValueKind == JsonValueKind.Array) chapters = ch.GetArrayLength();
            if (info.TryGetProperty("category", out var category) && category.ValueKind == JsonValueKind.Object)
                foreach (var c in category.EnumerateObject())
                {
                    if (c.Name == "meta")
                    {
                        fileName = Str(c.Value, "filename");
                        title = Str(c.Value, "title");
                        artist = Str(c.Value, "artist");
                        album = Str(c.Value, "album");
                        hasArt = Str(c.Value, "artwork_url") is { Length: > 0 };
                    }
                    else if (c.Value.ValueKind == JsonValueKind.Object && c.Name.LastIndexOf(' ') is > 0 and var space
                             && int.TryParse(c.Name[(space + 1)..], out var id))
                    {
                        // « Flux 2 » / « Stream 2 » : clés traduites selon la langue de VLC (« Type_ », « Langue_ »...).
                        string? type = null, language = null;
                        foreach (var p in c.Value.EnumerateObject())
                        {
                            if (p.Value.ValueKind != JsonValueKind.String) continue;
                            if (p.Name.StartsWith("Type", StringComparison.OrdinalIgnoreCase)) type = p.Value.GetString();
                            else if (p.Name.StartsWith("Lang", StringComparison.OrdinalIgnoreCase)) language = p.Value.GetString();
                        }
                        if (type is not null) streams.Add((id, type, language));
                    }
                }
        }
        return new VlcStatus(
            Str(e, "state") ?? "stopped", Int(e, "currentplid", -1), Num(e, "time"), Num(e, "length"), Int(e, "volume", 0),
            Bool(e, "fullscreen"), Bool(e, "random"), Bool(e, "loop"), Bool(e, "repeat"), Num(e, "rate", 1),
            fileName, title, artist, album, hasArt, chapters, streams.OrderBy(s => s.Item1).ToList());
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double Num(JsonElement e, string name, double fallback = 0) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;

    private static int Int(JsonElement e, string name, int fallback) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : fallback;

    /// <summary>VLC donne fullscreen en booléen ou en nombre selon les cas.</summary>
    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.Number && v.GetDouble() != 0);
}
