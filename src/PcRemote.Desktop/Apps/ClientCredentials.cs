using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Clé d'application (Client ID + Client Secret) d'une API de musique, échangée contre un accès temporaire
/// (OAuth « client credentials »). La clé est saisie dans la fenêtre du PC : Applications › nom de l'application.
/// </summary>
/// <param name="service">Nom affiché (ex. "TIDAL", "Spotify").</param>
/// <param name="tokenUrl">Adresse qui délivre l'accès.</param>
public sealed class ClientCredentials(string service, string tokenUrl)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token, _tokenFor;
    private DateTimeOffset _expires;

    /// <summary>Clé enregistrée (relue à chaque recherche).</summary>
    public Func<(string? ClientId, string? ClientSecret)> Read { get; set; } = () => (null, null);

    private string Where => $"dans PC Remote sur le PC : Applications › {service}";

    /// <summary>Accès en cours, renouvelé quand il expire.</summary>
    public async Task<string> TokenAsync(CancellationToken ct)
    {
        var (clientId, clientSecret) = Read();
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            throw new SearchUnavailableException($"Pour chercher sur {service}, renseigne la clé {service} {Where}.");

        await _gate.WaitAsync(ct);
        try
        {
            var key = $"{clientId}:{clientSecret}";
            if (_token is not null && _tokenFor == key && DateTimeOffset.UtcNow < _expires) return _token;
            (_token, _expires) = await RequestAsync(clientId, clientSecret, ct);
            _tokenFor = key;
            return _token;
        }
        finally { _gate.Release(); }
    }

    /// <summary>L'accès a été refusé par l'API : on en redemandera un.</summary>
    public void Forget() => _token = null;

    /// <summary>Vérifie une clé (ex. depuis les réglages) : lève <see cref="SearchUnavailableException"/> si elle est refusée.</summary>
    public async Task TestAsync(string clientId, string clientSecret, CancellationToken ct) => await RequestAsync(clientId, clientSecret, ct);

    private async Task<(string Token, DateTimeOffset Expires)> RequestAsync(string clientId, string clientSecret, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId.Trim()}:{clientSecret.Trim()}")));
        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Forbidden)
            throw new SearchUnavailableException($"La clé {service} est refusée. Vérifie le Client ID et le Client Secret {Where}.");
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var token = doc.RootElement.TryGetProperty("access_token", out var t) ? t.GetString() : null;
        if (string.IsNullOrEmpty(token)) throw new SearchUnavailableException($"{service} n’a pas donné d’accès à la recherche.");
        var expiresIn = doc.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
        return (token, DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn - 60)));
    }
}
