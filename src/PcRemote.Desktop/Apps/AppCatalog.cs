namespace PcRemote.Desktop.Apps;

/// <summary>Ce que la fenêtre du PC montre d'une application : sa description et son icône, dessinée sur 100 × 100.</summary>
/// <param name="IconBackground">Fond de l'icône (#RRGGBB).</param>
/// <param name="IconPath">Dessin blanc de l'icône (chemin SVG, même dessin que sur le téléphone).</param>
public sealed record AppInfo(RemoteApp App, string Description, string IconBackground, string IconPath);

public static class AppCatalog
{
    public static readonly IReadOnlyList<AppInfo> All =
    [
        new(YouTubeRemote.App, "Lecture, vidéos, volume, plein écran et recherche de vidéos", "#FF0000",
            "M79.7197 35.7481C79.3753 34.4366 78.6844 33.239 77.7176 32.2776C76.7509 31.3162 75.5431 30.6254 74.2175 30.2759C66.1812 29.3399 58.0917 28.9181 50 29.0131C41.9084 28.9181 33.819 29.3399 25.7825 30.2759C24.457 30.6254 23.2492 31.3162 22.2825 32.2776C21.3158 33.239 20.6249 34.4366 20.2803 35.7481C19.4 40.6231 18.9719 45.5673 19.0016 50.5191C18.9705 55.4965 19.3985 60.4662 20.2803 65.3667C20.6427 66.657 21.3416 67.8307 22.3071 68.7709C23.2726 69.7111 24.4709 70.3846 25.7825 70.724C33.819 71.66 41.9084 72.0821 50 71.9868C58.0917 72.0821 66.1812 71.66 74.2175 70.724C75.5291 70.3846 76.7276 69.7111 77.6928 68.7709C78.6584 67.8307 79.3575 66.657 79.7197 65.3667C80.6017 60.4662 81.0294 55.4965 80.9984 50.5191C81.0283 45.5673 80.6001 40.6231 79.7197 35.7481ZM43.6453 59.6649V41.4499L59.8807 50.5191L43.6453 59.6266V59.6649Z"),
        new(TidalRemote.App, "Morceau en cours avec pochette, lecture, volume et recherche — TIDAL reste en arrière-plan", "#000000",
            "M60.333 62.999L50 73.333L39.667 62.999L50 52.666L60.333 62.999ZM39.667 42.333L29.333 52.666L19 42.333L29.333 32L39.667 42.333ZM60.333 42.333L50 52.666L39.667 42.333L50 32L60.333 42.333ZM81 42.333L70.667 52.666L60.333 42.333L70.667 32L81 42.333Z"),
    ];
}
