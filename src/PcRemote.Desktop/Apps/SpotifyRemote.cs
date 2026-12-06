using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Apps;

/// <summary>Télécommande Spotify (application Spotify pour Windows, installateur classique ou Microsoft Store).</summary>
public sealed class SpotifyRemote(RemoteHub hub) : MusicRemote(hub, App)
{
    public static readonly RemoteApp App = new("spotify", "Spotify", "#1ED760", "/apps/spotify.svg");

    protected override string ProcessName => "Spotify";
    protected override string OpenUri => "spotify:";

    /// <summary>spotify:track:… / spotify:album:… ; si Spotify ouvre seulement la page, la lecture est relancée ensuite.</summary>
    protected override string? PlayUri(string id) => SpotifySearch.IsPlayableId(id) ? $"spotify:{id}" : null;

    protected override Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct) => SpotifySearch.SearchAsync(query, ct);

    /// <summary>Sans morceau chargé, Spotify peut annoncer son propre nom (« Spotify », « Spotify Premium »...).</summary>
    protected override bool IsPlaceholderTitle(string title) => title.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase) && title.Length <= 16;

    /// <summary>Installé : installateur classique (%APPDATA%\Spotify), ou application du Microsoft Store.</summary>
    public static bool IsInstalled() =>
        Installation.HasFile(@"%APPDATA%\Spotify\Spotify.exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps\Spotify.exe")
        || Installation.HasProtocol("spotify");
}
