using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PcRemote.Desktop.Apps;

/// <summary>Une vidéo trouvée par la recherche, telle qu'elle est envoyée au téléphone.</summary>
/// <param name="Duration">Ex. "12:34", ou null pour un direct.</param>
/// <param name="Info">Ex. "1,2 M vues · il y a 3 ans".</param>
public sealed record VideoResult(string Id, string Title, string? Channel, string? Duration, string? Info, bool Live, string Thumbnail);

/// <summary>
/// Recherche de vidéos YouTube, faite par le PC (pas besoin de clé d'API) : on lit les résultats
/// que YouTube met dans sa page de recherche. Les Shorts et les playlists sont ignorés.
/// </summary>
public static partial class YouTubeSearch
{
    private const int MaxResults = 25;
    private static readonly HttpClient Http = CreateClient();

    public static async Task<IReadOnlyList<VideoResult>> SearchAsync(string query, CancellationToken ct)
    {
        // Résultats dans la langue de l'application (durées, vues, « il y a... »), pour le pays de Windows.
        var region = System.Globalization.RegionInfo.CurrentRegion.TwoLetterISORegionName;
        var url = $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(query)}&hl={(L.Language == "zh" ? "zh-CN" : L.Language)}" + (region.Length == 2 ? $"&gl={region}" : "");
        var html = await Http.GetStringAsync(url, ct);

        var match = InitialData().Match(html);
        if (!match.Success) return [];

        using var doc = JsonDocument.Parse(match.Groups[1].Value);
        var results = new List<VideoResult>();
        var seen = new HashSet<string>();
        foreach (var video in FindAll(doc.RootElement, "videoRenderer"))
        {
            if (Parse(video) is { } result && seen.Add(result.Id)) results.Add(result);
            if (results.Count >= MaxResults) break;
        }
        return results;
    }

    /// <summary>Identifiant de vidéo YouTube valide (11 caractères) : seul ce qu'on accepte d'ouvrir sur le PC.</summary>
    public static bool IsVideoId(string? id) => id is not null && VideoId().IsMatch(id);

    private static VideoResult? Parse(JsonElement v)
    {
        if (!v.TryGetProperty("videoId", out var idProp) || idProp.GetString() is not { } id || !IsVideoId(id)) return null;
        var title = Text(v, "title");
        if (string.IsNullOrWhiteSpace(title)) return null;

        var duration = Text(v, "lengthText");
        var live = duration is null && v.TryGetProperty("badges", out _);
        var views = Text(v, "shortViewCountText") ?? Text(v, "viewCountText");
        var published = Text(v, "publishedTimeText");
        if (L.Language == "fr")
        {
            if (views is not null && !live && !views.Contains("vue", StringComparison.OrdinalIgnoreCase)) views += " vues"; // "120 M" → "120 M vues"
            if (published is not null) published = ShortAgo().Replace(published, m => m.Groups[1].Value + (m.Groups[2].Value == "a" ? " ans" : " mois"));
        }
        var info = string.Join(" · ", new[] { views, published }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return new VideoResult(id, title, Text(v, "ownerText"), duration, info.Length > 0 ? info : null, live,
            $"https://i.ytimg.com/vi/{id}/mqdefault.jpg");
    }

    /// <summary>Texte YouTube : soit { "simpleText": "..." }, soit { "runs": [{ "text": "..." }, ...] }.</summary>
    private static string? Text(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var node) || node.ValueKind != JsonValueKind.Object) return null;
        if (node.TryGetProperty("simpleText", out var simple)) return simple.GetString();
        if (!node.TryGetProperty("runs", out var runs) || runs.ValueKind != JsonValueKind.Array) return null;
        var sb = new StringBuilder();
        foreach (var run in runs.EnumerateArray())
            if (run.TryGetProperty("text", out var t)) sb.Append(t.GetString());
        return sb.Length > 0 ? sb.ToString() : null;
    }

    /// <summary>Tous les objets portant ce nom, où qu'ils soient dans la page (la structure change souvent).</summary>
    private static IEnumerable<JsonElement> FindAll(JsonElement element, string name)
    {
        var stack = new Stack<JsonElement>();
        stack.Push(element);
        var found = new List<JsonElement>();
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            if (e.ValueKind == JsonValueKind.Object)
            {
                var children = new List<JsonElement>();
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Name == name && p.Value.ValueKind == JsonValueKind.Object) found.Add(p.Value);
                    else children.Add(p.Value);
                }
                for (var i = children.Count - 1; i >= 0; i--) stack.Push(children[i]); // garde l'ordre de la page
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                var items = e.EnumerateArray().ToList();
                for (var i = items.Count - 1; i >= 0; i--) stack.Push(items[i]);
            }
        }
        return found;
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(L.Language);
        client.DefaultRequestHeaders.Add("Cookie", "SOCS=CAI; CONSENT=YES+1"); // évite la page « Avant d'accéder à YouTube »
        return client;
    }

    [GeneratedRegex(@"var ytInitialData = (\{.*?\});</script>", RegexOptions.Singleline)]
    private static partial Regex InitialData();

    // "il y a 9 a" → "il y a 9 ans", "il y a 6 m." → "il y a 6 mois" (abréviations de YouTube)
    [GeneratedRegex(@"(\d+) (a|m\.)$")]
    private static partial Regex ShortAgo();

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoId();
}
