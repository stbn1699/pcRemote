namespace PcRemote.Desktop.Apps;

/// <summary>Ce que la fenêtre du PC montre d'une application : sa description et son icône, dessinée sur 100 × 100.</summary>
/// <param name="IconBackground">Fond de l'icône (#RRGGBB).</param>
/// <param name="IconPath">Dessin blanc de l'icône (chemin SVG, même dessin que sur le téléphone ; « F1 » au début : les formes qui se chevauchent s'additionnent).</param>
/// <param name="IsInstalled">Application présente sur le PC (null : rien à installer, ex. un site web).</param>
/// <param name="InstallUrl">Page de téléchargement, ouverte par le bouton « Installer ».</param>
/// <param name="Key">Clé d'API pour la recherche (null : pas de clé à renseigner).</param>
public sealed record AppInfo(RemoteApp App, string Description, string IconBackground, string IconPath,
                             Func<bool>? IsInstalled = null, string? InstallUrl = null, ApiKeyInfo? Key = null)
{
    public bool Installed => IsInstalled?.Invoke() ?? true;
}

/// <summary>Clé d'API d'une application, et où la créer.</summary>
/// <param name="DeveloperUrl">Page où créer l'application développeur (ex. https://developer.spotify.com/dashboard).</param>
/// <param name="Help">Explication affichée au-dessus des champs, avant le lien.</param>
/// <param name="HelpAfter">Suite de l'explication, après le lien.</param>
public sealed record ApiKeyInfo(ClientCredentials Credentials, string DeveloperUrl, string Help, string HelpAfter);

public static class AppCatalog
{
    public static readonly IReadOnlyList<AppInfo> All =
    [
        new(YouTubeRemote.App, "Lecture, vidéos, volume, plein écran et recherche de vidéos", "#FF0000",
            "M79.7197 35.7481C79.3753 34.4366 78.6844 33.239 77.7176 32.2776C76.7509 31.3162 75.5431 30.6254 74.2175 30.2759C66.1812 29.3399 58.0917 28.9181 50 29.0131C41.9084 28.9181 33.819 29.3399 25.7825 30.2759C24.457 30.6254 23.2492 31.3162 22.2825 32.2776C21.3158 33.239 20.6249 34.4366 20.2803 35.7481C19.4 40.6231 18.9719 45.5673 19.0016 50.5191C18.9705 55.4965 19.3985 60.4662 20.2803 65.3667C20.6427 66.657 21.3416 67.8307 22.3071 68.7709C23.2726 69.7111 24.4709 70.3846 25.7825 70.724C33.819 71.66 41.9084 72.0821 50 71.9868C58.0917 72.0821 66.1812 71.66 74.2175 70.724C75.5291 70.3846 76.7276 69.7111 77.6928 68.7709C78.6584 67.8307 79.3575 66.657 79.7197 65.3667C80.6017 60.4662 81.0294 55.4965 80.9984 50.5191C81.0283 45.5673 80.6001 40.6231 79.7197 35.7481ZM43.6453 59.6649V41.4499L59.8807 50.5191L43.6453 59.6266V59.6649Z"),
        new(TidalRemote.App, "Morceau en cours avec pochette, lecture, volume et recherche — TIDAL reste en arrière-plan", "#000000",
            "M60.333 62.999L50 73.333L39.667 62.999L50 52.666L60.333 62.999ZM39.667 42.333L29.333 52.666L19 42.333L29.333 32L39.667 42.333ZM60.333 42.333L50 52.666L39.667 42.333L50 32L60.333 42.333ZM81 42.333L70.667 52.666L60.333 42.333L70.667 32L81 42.333Z",
            TidalRemote.IsInstalled, "https://tidal.com/download",
            new(TidalSearch.Key, "https://developer.tidal.com/dashboard",
                "La recherche passe par l'API officielle de TIDAL. Crée une application gratuite sur ",
                " (connexion avec ton compte TIDAL), puis colle ici son Client ID et son Client Secret.")),
        new(SpotifyRemote.App, "Morceau en cours avec pochette, lecture, volume et recherche — Spotify reste en arrière-plan", "#1ED760",
            "M68.3375 46.4822C58.3446 40.548 41.8626 40.0021 32.323 42.8973C30.7912 43.3625 29.1713 42.4975 28.7071 40.9657C28.2429 39.433 29.1069 37.814 30.6401 37.3484C41.5901 34.0246 59.7934 34.6664 71.297 41.4952C72.675 42.3131 73.1273 44.0928 72.3103 45.468C71.4928 46.846 69.7122 47.3002 68.3375 46.4822ZM68.0102 55.2719C67.3096 56.4093 65.822 56.7658 64.6859 56.0674C56.355 50.9467 43.6518 49.4632 33.7955 52.4552C32.5175 52.8413 31.1673 52.1206 30.7793 50.8449C30.3941 49.5668 31.1153 48.2194 32.391 47.8305C43.65 44.4141 57.6467 46.0687 67.2151 51.949C68.3511 52.6487 68.7085 54.1367 68.0102 55.2719ZM64.2172 63.7128C63.6599 64.6261 62.4704 64.9123 61.5602 64.3559C54.2809 59.9066 45.1179 58.9019 34.3272 61.3667C33.2875 61.605 32.2509 60.9532 32.014 59.9139C31.7757 58.8741 32.4248 57.8375 33.4673 57.6002C45.2759 54.9008 55.4052 56.0624 63.5759 61.0559C64.4869 61.6118 64.774 62.8022 64.2172 63.7128ZM50 19C32.8794 19 19 32.879 19 49.9995C19 67.122 32.8794 81 50 81C67.121 81 81 67.122 81 49.9995C81 32.879 67.121 19 50 19Z",
            SpotifyRemote.IsInstalled, "https://www.spotify.com/fr/download/windows/",
            new(SpotifySearch.Key, "https://developer.spotify.com/dashboard",
                "La recherche passe par l'API officielle de Spotify. Crée une application gratuite sur ",
                " (connexion avec ton compte Spotify, option « Web API »), puis colle ici son Client ID et son Client Secret.")),
        new(DeezerRemote.App, "Morceau en cours avec pochette, lecture, volume et recherche — Deezer reste en arrière-plan", "#A238FF",
            "F1 M18 37.3A2.03 7.43 0 1 0 22.06 37.3A2.03 7.43 0 1 0 18 37.3ZM22.83 38.95A3.3 16.63 0 1 0 29.43 38.95A3.3 16.63 0 1 0 22.83 38.95ZM28.29 41.75A4.44 23.49 0 1 0 37.17 41.75A4.44 23.49 0 1 0 28.29 41.75ZM36.79 47.78A4.32 25.65 0 1 0 45.43 47.78A4.32 25.65 0 1 0 36.79 47.78ZM44.03 56.35A5.97 25.4 0 1 0 55.97 56.35A5.97 25.4 0 1 0 44.03 56.35ZM54.57 47.78A4.32 25.65 0 1 0 63.21 47.78A4.32 25.65 0 1 0 54.57 47.78ZM62.83 41.75A4.44 23.49 0 1 0 71.71 41.75A4.44 23.49 0 1 0 62.83 41.75ZM70.57 38.95A3.3 16.63 0 1 0 77.17 38.95A3.3 16.63 0 1 0 70.57 38.95ZM77.94 37.3A2.03 7.43 0 1 0 82 37.3A2.03 7.43 0 1 0 77.94 37.3Z",
            DeezerRemote.IsInstalled, "https://www.deezer.com/fr/download"),
        new(Vlc.VlcRemote.App, "Ouvre un fichier, un dossier ou un disque depuis le téléphone ; les boutons s'adaptent à la vidéo, la musique ou les images", "#FF8800",
            "M45 18H55L58.6 30H41.4ZM39 38H61L64.6 50H35.4ZM33 58H67L70.6 70H29.4ZM22 73H78V79A3 3 0 0 1 75 82H25A3 3 0 0 1 22 79Z",
            Vlc.VlcClient.IsInstalled, "https://www.videolan.org/vlc/"),
    ];

    public static AppInfo? Find(string id) => All.FirstOrDefault(a => a.App.Id == id);
}
