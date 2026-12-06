using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace PcRemote.Desktop.Apps;

/// <summary>Un titre ou un album trouvé par la recherche TIDAL, tel qu'il est envoyé au téléphone.</summary>
/// <param name="Id">"track:123" ou "album:456" : ce que le téléphone renvoie quand on le touche.</param>
/// <param name="Info">Ex. "Titre · Royal Blood" ou "Album · 2014 · 10 titres".</param>
public sealed record MusicResult(string Id, string Title, string? Channel, string? Duration, string? Info, string? Thumbnail, bool Square = true);

/// <summary>Recherche impossible pour une raison à expliquer sur le téléphone (ex. clé TIDAL non renseignée).</summary>
public sealed class SearchUnavailableException(string message) : Exception(message);

/// <summary>
/// Recherche dans le catalogue TIDAL, par l'API officielle (https://developer.tidal.com).
/// Elle demande une clé d'application gratuite (Client ID + Client Secret), à renseigner dans les options de PC Remote.
/// </summary>
public static partial class TidalSearch
{
    private const string Api = "https://openapi.tidal.com/v2";
    private const string TokenUrl = "https://auth.tidal.com/v1/oauth2/token";
    private const int MaxTracks = 20, MaxAlbums = 10;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly SemaphoreSlim TokenGate = new(1, 1);
    private static string? _token, _tokenFor;
    private static DateTimeOffset _tokenExpires;

    /// <summary>Clé de l'application TIDAL (lue dans les réglages à chaque recherche).</summary>
    public static Func<(string? ClientId, string? ClientSecret)> Credentials { get; set; } = () => (null, null);

    public static async Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct)
    {
        var token = await TokenAsync(ct);
        var country = RegionInfo.CurrentRegion.TwoLetterISORegionName;
        if (country.Length != 2) country = "FR";

        // On demande titres, albums, leurs artistes et leurs pochettes. Si TIDAL refuse la demande (forme de l'API
        // ou nombre d'inclusions), on essaie des variantes plus simples.
        var q = Uri.EscapeDataString(query);
        string[] includes = ["tracks.artists,tracks.albums.coverArt,albums.artists,albums.coverArt", "tracks.albums.coverArt,albums.coverArt", "tracks,albums"];
        string? json = null;
        foreach (var include in includes)
        {
            json = await GetAsync($"{Api}/searchResults?filter%5Bquery%5D={q}&countryCode={country}&explicitFilter=INCLUDE&include={include}", token, ct)
                ?? await GetAsync($"{Api}/searchResults/{q}?countryCode={country}&explicitFilter=INCLUDE&include={include}", token, ct);
            if (json is not null) break;
        }
        if (json is null) throw new SearchUnavailableException("TIDAL n’a pas accepté la recherche.");

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var included = new Dictionary<(string, string), JsonElement>();
        if (root.TryGetProperty("included", out var inc) && inc.ValueKind == JsonValueKind.Array)
            foreach (var r in inc.EnumerateArray())
                if (Str(r, "type") is { } type && Str(r, "id") is { } id) included[(type, id)] = r;

        var data = root.TryGetProperty("data", out var d) ? (d.ValueKind == JsonValueKind.Array ? d.EnumerateArray().FirstOrDefault() : d) : default;

        var results = new List<MusicResult>();
        foreach (var track in Related(data, "tracks", included).Take(MaxTracks))
        {
            var album = Related(track, "albums", included).FirstOrDefault();
            var artists = Artists(track, included);
            var info = string.Join(" · ", new[] { "Titre", album.ValueKind == JsonValueKind.Object ? Attr(album, "title") : null }.Where(s => !string.IsNullOrEmpty(s)));
            results.Add(new MusicResult($"track:{Str(track, "id")}", TitleWithVersion(track), artists, Duration(Attr(track, "duration")), info,
                album.ValueKind == JsonValueKind.Object ? Cover(album, included) : null));
        }
        foreach (var album in Related(data, "albums", included).Take(MaxAlbums))
        {
            var year = Attr(album, "releaseDate") is { Length: >= 4 } date ? date[..4] : null;
            var kind = Attr(album, "albumType") switch { "EP" => "EP", "SINGLE" => "Single", _ => "Album" };
            var count = album.TryGetProperty("attributes", out var a) && a.TryGetProperty("numberOfItems", out var n) && n.TryGetInt32(out var c)
                ? $"{c} titre{(c > 1 ? "s" : "")}" : null;
            results.Add(new MusicResult($"album:{Str(album, "id")}", TitleWithVersion(album), Artists(album, included), null,
                string.Join(" · ", new[] { kind, year, count }.Where(s => s is not null)), Cover(album, included)));
        }
        return results.Where(r => IsPlayableId(r.Id)).ToList();
    }

    /// <summary>"track:123" ou "album:456" : seul ce qu'on accepte de lancer sur le PC.</summary>
    public static bool IsPlayableId(string? id) => id is not null && PlayableId().IsMatch(id);

    // ---- Accès à l'API ------------------------------------------------------

    private static async Task<string> TokenAsync(CancellationToken ct)
    {
        var (clientId, clientSecret) = Credentials();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            throw new SearchUnavailableException("Pour chercher sur TIDAL, renseigne la clé TIDAL dans PC Remote sur le PC : Applications › TIDAL.");

        await TokenGate.WaitAsync(ct);
        try
        {
            if (_token is not null && _tokenFor == clientId && DateTimeOffset.UtcNow < _tokenExpires) return _token;

            (_token, _tokenExpires) = await RequestTokenAsync(clientId, clientSecret, ct);
            _tokenFor = clientId;
            return _token;
        }
        finally { TokenGate.Release(); }
    }

    /// <summary>Oublie l'accès en cours (ex. la clé vient de changer).</summary>
    public static void ForgetToken() => _token = null;

    /// <summary>Vérifie une clé (ex. depuis les réglages) : lève <see cref="SearchUnavailableException"/> si TIDAL la refuse.</summary>
    public static async Task TestAsync(string clientId, string clientSecret, CancellationToken ct) =>
        await RequestTokenAsync(clientId, clientSecret, ct);

    private static async Task<(string Token, DateTimeOffset Expires)> RequestTokenAsync(string clientId, string clientSecret, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId.Trim()}:{clientSecret.Trim()}")));
        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Forbidden)
            throw new SearchUnavailableException("La clé TIDAL est refusée. Vérifie le Client ID et le Client Secret dans PC Remote sur le PC : Applications › TIDAL.");
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var token = doc.RootElement.TryGetProperty("access_token", out var t) ? t.GetString() : null;
        if (string.IsNullOrEmpty(token)) throw new SearchUnavailableException("TIDAL n’a pas donné d’accès à la recherche.");
        var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
        return (token, DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60)));
    }

    /// <summary>Contenu de la réponse, ou null si l'adresse n'existe pas (404 / 400).</summary>
    private static async Task<string?> GetAsync(string url, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.api+json");
        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest) return null;
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) { _token = null; throw new SearchUnavailableException("TIDAL a refusé la recherche. Réessaie dans un instant."); }
        if ((int)response.StatusCode == 429) throw new SearchUnavailableException("Trop de recherches d’un coup : réessaie dans quelques secondes.");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
    }

    // ---- Lecture de la réponse (format JSON:API) ----------------------------

    /// <summary>Ressources liées (ex. les titres d'un résultat de recherche), retrouvées dans "included".</summary>
    private static IEnumerable<JsonElement> Related(JsonElement resource, string relationship, Dictionary<(string, string), JsonElement> included)
    {
        if (resource.ValueKind != JsonValueKind.Object
            || !resource.TryGetProperty("relationships", out var rels) || !rels.TryGetProperty(relationship, out var rel)
            || !rel.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) yield break;
        foreach (var link in data.EnumerateArray())
            if (Str(link, "type") is { } type && Str(link, "id") is { } id && included.TryGetValue((type, id), out var r)) yield return r;
    }

    private static string? Artists(JsonElement resource, Dictionary<(string, string), JsonElement> included)
    {
        var names = Related(resource, "artists", included).Select(a => Attr(a, "name")).Where(n => !string.IsNullOrEmpty(n)).ToList();
        return names.Count > 0 ? string.Join(", ", names) : null;
    }

    /// <summary>Pochette de l'album, dans la taille la plus proche de 320 px.</summary>
    private static string? Cover(JsonElement album, Dictionary<(string, string), JsonElement> included)
    {
        foreach (var art in Related(album, "coverArt", included))
        {
            if (!art.TryGetProperty("attributes", out var a) || !a.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) continue;
            var best = files.EnumerateArray()
                .Select(f => (Href: Str(f, "href"), Width: f.TryGetProperty("meta", out var m) && m.TryGetProperty("width", out var w) && w.TryGetInt32(out var px) ? px : 0))
                .Where(f => f.Href is not null && f.Href.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Math.Abs(f.Width - 320))
                .FirstOrDefault();
            if (best.Href is not null) return best.Href;
        }
        return null;
    }

    private static string TitleWithVersion(JsonElement resource)
    {
        var title = Attr(resource, "title") ?? "";
        return Attr(resource, "version") is { Length: > 0 } version ? $"{title} ({version})" : title;
    }

    /// <summary>Durée ISO 8601 ("PT3M58S") → "3:58".</summary>
    private static string? Duration(string? iso)
    {
        if (iso is null) return null;
        try
        {
            var t = XmlConvert.ToTimeSpan(iso);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        }
        catch (FormatException) { return null; }
    }

    private static string? Attr(JsonElement resource, string name) =>
        resource.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object ? Str(a, name) : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex("^(track|album):[0-9]{1,12}$")]
    private static partial Regex PlayableId();
}
