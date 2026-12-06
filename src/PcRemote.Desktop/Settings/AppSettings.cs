using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace PcRemote.Desktop.Settings;

/// <summary>
/// Réglages du PC, enregistrés dans %APPDATA%\PcRemote\settings.json
/// (%APPDATA%\PcRemote.Dev pour la version de développement, qui a donc sa propre clé et son propre port).
/// </summary>
public sealed class AppSettings
{
    public int Port { get; set; } = Edition.DefaultPort;

    /// <summary>Lancer PC Remote à l'ouverture de la session Windows (version officielle uniquement).</summary>
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Clé d'appairage : contenue dans le QR code, exigée de chaque téléphone.</summary>
    public string PairingToken { get; set; } = "";

    /// <summary>Adresse choisie pour le QR code (vide = automatique).</summary>
    public string? PreferredAddress { get; set; }

    /// <summary>Applications masquées sur le téléphone (ex. "youtube"). Une nouvelle application est donc visible par défaut.</summary>
    public List<string> HiddenApps { get; set; } = [];

    public bool IsAppVisible(string id) => !HiddenApps.Contains(id);

    /// <summary>Clé d'application TIDAL (developer.tidal.com), pour la recherche de titres et d'albums.</summary>
    public string? TidalClientId { get; set; }
    public string? TidalClientSecret { get; set; }

    private static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Edition.DataFolder, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        AppSettings settings;
        try { settings = File.Exists(FilePath) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { settings = new(); }

        if (string.IsNullOrWhiteSpace(settings.PairingToken))
        {
            settings.PairingToken = NewToken();
            settings.Save();
        }
        return settings;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    /// <summary>Nouvelle clé : les téléphones déjà appairés devront rescanner le QR code.</summary>
    public void ResetToken()
    {
        PairingToken = NewToken();
        Save();
    }

    public bool IsValidToken(string? token) =>
        token is not null &&
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(token), System.Text.Encoding.UTF8.GetBytes(PairingToken));

    private static string NewToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}
