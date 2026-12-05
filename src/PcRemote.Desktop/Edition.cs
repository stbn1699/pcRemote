using PcRemote.Desktop.Updates;

namespace PcRemote.Desktop;

/// <summary>
/// Version officielle (installée depuis une release) ou version de développement (compilée sur place, version 0.0.0).
/// Les deux peuvent tourner en même temps sans se gêner : verrou d'instance, réglages, port et clé d'association séparés.
/// </summary>
public static class Edition
{
    public static bool IsDev => Updater.IsDevBuild;

    /// <summary>Nom affiché (fenêtre, icône près de l'horloge, nom du PC dans le QR code).</summary>
    public static string Name => IsDev ? "PC Remote (dev)" : "PC Remote";

    /// <summary>Nom du verrou « une seule instance » (et du signal « afficher la fenêtre »).</summary>
    public static string InstanceName => IsDev ? "PcRemote.Desktop.Dev.SingleInstance" : "PcRemote.Desktop.SingleInstance";

    /// <summary>Dossier des réglages dans %APPDATA%.</summary>
    public static string DataFolder => IsDev ? "PcRemote.Dev" : "PcRemote";

    /// <summary>Port par défaut du serveur pour les téléphones.</summary>
    public static int DefaultPort => IsDev ? 8766 : 8765;
}
