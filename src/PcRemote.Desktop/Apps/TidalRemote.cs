using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Apps;

/// <summary>Télécommande TIDAL (application TIDAL pour Windows).</summary>
public sealed class TidalRemote(RemoteHub hub) : MusicRemote(hub, App)
{
    public static readonly RemoteApp App = new("tidal", "TIDAL", "#33FFEE", "/apps/tidal.svg");

    protected override string ProcessName => "TIDAL";
    protected override string OpenUri => "tidal://";

    /// <summary>« ?play=true » : TIDAL lance la lecture au lieu d'afficher seulement la page.</summary>
    protected override string? PlayUri(string id) =>
        TidalSearch.IsPlayableId(id) ? $"tidal://{id.Replace(':', '/')}?play=true" : null;

    protected override Task<IReadOnlyList<MusicResult>> SearchAsync(string query, CancellationToken ct) => TidalSearch.SearchAsync(query, ct);

    /// <summary>Pendant son chargement, TIDAL annonce l'adresse de sa page (« desktop.tidal.com// ») au lieu d'un morceau.</summary>
    protected override bool IsPlaceholderTitle(string title) => title.Contains("tidal.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Installé : le lien tidal:// est enregistré dans Windows.</summary>
    public static bool IsInstalled() => Installation.HasProtocol("tidal");
}
