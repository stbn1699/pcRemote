using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Recherche dans le catalogue Spotify, par l'API officielle (https://developer.spotify.com).
/// Elle demande une clé d'application gratuite (Client ID + Client Secret), à renseigner dans la fenêtre du PC.
/// </summary>
public static partial class SpotifySearch
{
    private const int MaxTracks = 20, MaxAlbums = 10;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Clé de l'application Spotify (developer.spotify.com).</summary>
    public static readonly ClientCredentials Key = new("Spotify", "https://accounts.spotify.com/api/token");

    public static async Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct)
    {
        var token = await Key.TokenAsync(ct);
        var market = RegionInfo.CurrentRegion.TwoLetterISORegionName;
        if (market.Length != 2) market = "FR";

        var results = new List<MusicResult>();
        using (var tracks = await GetAsync($"search?type=track&limit={MaxTracks}&market={market}&q={Uri.EscapeDataString(query)}", token, ct))
            foreach (var t in Items(tracks.RootElement, "tracks"))
            {
                if (Str(t, "id") is not { } id) continue;
                var album = t.TryGetProperty("album", out var a) ? a : default;
                var info = string.Join(" · ", new[] { "Titre", album.ValueKind == JsonValueKind.Object ? Str(album, "name") : null }.Where(s => !string.IsNullOrEmpty(s)));
                results.Add(new MusicResult($"track:{id}", Str(t, "name") ?? "", Artists(t), Duration(t), info,
                    album.ValueKind == JsonValueKind.Object ? Cover(album) : null));
            }
        using (var albums = await GetAsync($"search?type=album&limit={MaxAlbums}&market={market}&q={Uri.EscapeDataString(query)}", token, ct))
            foreach (var a in Items(albums.RootElement, "albums"))
            {
                if (Str(a, "id") is not { } id) continue;
                var kind = Str(a, "album_type") switch { "single" => "Single", "compilation" => "Compilation", _ => "Album" };
                var year = Str(a, "release_date") is { Length: >= 4 } date ? date[..4] : null;
                var count = a.TryGetProperty("total_tracks", out var n) && n.TryGetInt32(out var c) ? $"{c} titre{(c > 1 ? "s" : "")}" : null;
                results.Add(new MusicResult($"album:{id}", Str(a, "name") ?? "", Artists(a), null,
                    string.Join(" · ", new[] { kind, year, count }.Where(s => s is not null)), Cover(a)));
            }
        return results.Where(r => IsPlayableId(r.Id)).ToList();
    }

    /// <summary>"track:…" ou "album:…" avec un identifiant Spotify (22 caractères) : seul ce qu'on accepte de lancer sur le PC.</summary>
    public static bool IsPlayableId(string? id) => id is not null && PlayableId().IsMatch(id);

    private static async Task<JsonDocument> GetAsync(string path, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.spotify.com/v1/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { Key.Forget(); throw new SearchUnavailableException("Spotify a refusé la recherche. Réessaie dans un instant."); }
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden) throw new SearchUnavailableException("Spotify refuse la recherche à cette clé. Vérifie l’application sur developer.spotify.com.");
        if ((int)response.StatusCode == 429) throw new SearchUnavailableException("Trop de recherches d’un coup : réessaie dans quelques secondes.");
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }

    private static IEnumerable<JsonElement> Items(JsonElement root, string kind) =>
        root.TryGetProperty(kind, out var list) && list.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).ToList()
            : [];

    private static string? Artists(JsonElement e)
    {
        if (!e.TryGetProperty("artists", out var artists) || artists.ValueKind != JsonValueKind.Array) return null;
        var names = artists.EnumerateArray().Select(a => Str(a, "name")).Where(n => !string.IsNullOrEmpty(n)).ToList();
        return names.Count > 0 ? string.Join(", ", names) : null;
    }

    /// <summary>Pochette dans la taille la plus proche de 300 px.</summary>
    private static string? Cover(JsonElement album)
    {
        if (!album.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array) return null;
        return images.EnumerateArray()
            .Select(i => (Url: Str(i, "url"), Width: i.TryGetProperty("width", out var w) && w.TryGetInt32(out var px) ? px : 0))
            .Where(i => i.Url is not null && i.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => Math.Abs(i.Width - 300))
            .Select(i => i.Url).FirstOrDefault();
    }

    private static string? Duration(JsonElement track)
    {
        if (!track.TryGetProperty("duration_ms", out var d) || !d.TryGetInt64(out var ms)) return null;
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("^(track|album):[A-Za-z0-9]{22}$")]
    private static partial Regex PlayableId();
}
