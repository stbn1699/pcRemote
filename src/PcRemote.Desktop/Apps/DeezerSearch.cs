using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcRemote.Desktop.Apps;

/// <summary>Recherche dans le catalogue Deezer, par son API publique (https://developers.deezer.com) : aucune clé à renseigner.</summary>
public static partial class DeezerSearch
{
    private const string Api = "https://api.deezer.com";
    private const int MaxTracks = 20, MaxAlbums = 10;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Titre de chaque morceau trouvé ("track:123" → "Stranded") : pour vérifier ensuite que c'est bien lui qui joue.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Titles = new();

    /// <summary>Titre d'un morceau trouvé par une recherche récente (null pour un album, ou inconnu).</summary>
    public static string? TitleOf(string id) => Titles.GetValueOrDefault(id);

    public static async Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct)
    {
        var q = Uri.EscapeDataString(query);
        var tracksTask = GetAsync($"{Api}/search?q={q}&limit={MaxTracks}", ct);
        var albumsTask = GetAsync($"{Api}/search/album?q={q}&limit={MaxAlbums}", ct);
        using var tracks = await tracksTask;
        using var albums = await albumsTask;

        var results = new List<MusicResult>();
        foreach (var t in Items(tracks.RootElement))
        {
            if (Id(t) is not { } id || Str(t, "type") is not (null or "track")) continue;
            var album = t.TryGetProperty("album", out var a) && a.ValueKind == JsonValueKind.Object ? a : default;
            var info = string.Join(" · ", new[] { "Titre", album.ValueKind == JsonValueKind.Object ? Str(album, "title") : null }.Where(s => !string.IsNullOrEmpty(s)));
            if (Str(t, "title") is { Length: > 0 } plain) Titles[$"track:{id}"] = plain;
            results.Add(new MusicResult($"track:{id}", TitleWithVersion(t), ArtistName(t), Duration(t), info,
                album.ValueKind == JsonValueKind.Object ? Cover(album) : null));
        }
        foreach (var a in Items(albums.RootElement))
        {
            if (Id(a) is not { } id) continue;
            var kind = Str(a, "record_type") switch { "single" => "Single", "ep" => "EP", "compile" => "Compilation", _ => "Album" };
            var count = a.TryGetProperty("nb_tracks", out var n) && n.TryGetInt32(out var c) ? $"{c} titre{(c > 1 ? "s" : "")}" : null;
            results.Add(new MusicResult($"album:{id}", Str(a, "title") ?? "", ArtistName(a), null,
                string.Join(" · ", new[] { kind, count }.Where(s => s is not null)), Cover(a)));
        }
        return results.Where(r => IsPlayableId(r.Id)).ToList();
    }

    /// <summary>"track:123" ou "album:456" : seul ce qu'on accepte de lancer sur le PC.</summary>
    public static bool IsPlayableId(string? id) => id is not null && PlayableId().IsMatch(id);

    /// <summary>Deezer répond toujours 200, avec {"error": …} en cas de problème (ex. code 4 : trop de requêtes).</summary>
    private static async Task<JsonDocument> GetAsync(string url, CancellationToken ct)
    {
        using var response = await Http.GetAsync(url, ct);
        if ((int)response.StatusCode == 429) throw new SearchUnavailableException("Trop de recherches d’un coup : réessaie dans quelques secondes.");
        response.EnsureSuccessStatusCode();
        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var error))
        {
            var code = error.TryGetProperty("code", out var c) && c.TryGetInt32(out var v) ? v : 0;
            doc.Dispose();
            throw new SearchUnavailableException(code == 4
                ? "Trop de recherches d’un coup : réessaie dans quelques secondes."
                : "Deezer n’a pas accepté la recherche.");
        }
        return doc;
    }

    private static IEnumerable<JsonElement> Items(JsonElement root) =>
        root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
            ? data.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).ToList()
            : [];

    private static string? Id(JsonElement e) =>
        e.TryGetProperty("id", out var id) && id.TryGetInt64(out var n) && n > 0 ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

    private static string? ArtistName(JsonElement e) =>
        e.TryGetProperty("artist", out var artist) && artist.ValueKind == JsonValueKind.Object ? Str(artist, "name") : null;

    private static string TitleWithVersion(JsonElement track)
    {
        var title = Str(track, "title") ?? "";
        var version = Str(track, "title_version");
        return string.IsNullOrWhiteSpace(version) || title.Contains(version, StringComparison.OrdinalIgnoreCase) ? title : $"{title} {version}";
    }

    /// <summary>Pochette 250 px (cover_medium), ou la grande si elle manque.</summary>
    private static string? Cover(JsonElement album) =>
        new[] { Str(album, "cover_medium"), Str(album, "cover_big") }
            .FirstOrDefault(u => u is not null && u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    private static string? Duration(JsonElement track)
    {
        if (!track.TryGetProperty("duration", out var d) || !d.TryGetInt32(out var seconds) || seconds <= 0) return null;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("^(track|album):[0-9]{1,15}$")]
    private static partial Regex PlayableId();
}
