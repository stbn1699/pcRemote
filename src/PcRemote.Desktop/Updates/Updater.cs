using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace PcRemote.Desktop.Updates;

/// <summary>Une version publiée sur GitHub, plus récente que celle qui tourne.</summary>
public sealed record ReleaseInfo(Version Version, string PageUrl, string? ExeUrl, string? ExeSha256);

/// <summary>
/// Mises à jour depuis les releases GitHub : compare la version de l'exe à la dernière release,
/// télécharge le nouveau PcRemote.exe et le met à la place de l'ancien.
/// </summary>
public static class Updater
{
    public const string Repository = "stbn1699/pcRemote";
    private const string ExeAssetName = "PcRemote.exe";
    public const string AfterUpdateArgument = "--after-update";

    private static readonly HttpClient Http = CreateClient();

    public static Version CurrentVersion { get; } = Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    /// <summary>Exe compilé sur le PC (pas une release GitHub) : on ne propose jamais de le « mettre à jour ».</summary>
    public static bool IsDevBuild => CurrentVersion == new Version(0, 0, 0);

    /// <summary>Version à afficher : "1.2.3", ou "dev" pour un build de développement.</summary>
    public static string DisplayVersion => IsDevBuild ? "dev" : CurrentVersion.ToString();

    private static string ExePath => Environment.ProcessPath!;
    private static string OldExePath => Path.ChangeExtension(ExePath, ".old.exe");
    private static string NewExePath => Path.ChangeExtension(ExePath, ".new.exe");

    /// <summary>Dernière release si elle est plus récente, sinon null. Ne lève pas d'erreur (pas de réseau = pas de mise à jour).</summary>
    public static async Task<ReleaseInfo?> CheckAsync(CancellationToken ct = default)
    {
        if (IsDevBuild) return null;
        try
        {
            using var response = await Http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", ct);
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (!TryParseVersion(root.GetProperty("tag_name").GetString(), out var latest) || latest <= CurrentVersion) return null;

            string? url = null, sha256 = null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                if (!string.Equals(asset.GetProperty("name").GetString(), ExeAssetName, StringComparison.OrdinalIgnoreCase)) continue;
                url = asset.GetProperty("browser_download_url").GetString();
                // GitHub fournit l'empreinte du fichier ("sha256:...") : on s'en sert pour vérifier le téléchargement.
                if (asset.TryGetProperty("digest", out var digest) && digest.GetString() is { } d && d.StartsWith("sha256:"))
                    sha256 = d["sha256:".Length..];
            }
            return new ReleaseInfo(latest, root.GetProperty("html_url").GetString()!, url, sha256);
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// Télécharge la nouvelle version, la met à la place de l'exe actuel et la lance.
    /// L'appelant doit ensuite quitter l'application. Lève une exception si c'est impossible
    /// (ex. exe dans un dossier protégé) : il faut alors proposer la page de téléchargement.
    /// </summary>
    public static async Task InstallAsync(ReleaseInfo release, IProgress<double>? progress, CancellationToken ct = default)
    {
        if (release.ExeUrl is null) throw new InvalidOperationException("Cette release ne contient pas PcRemote.exe.");

        // Téléchargé à côté de l'exe actuel (même disque, pour pouvoir le déplacer instantanément).
        using (var response = await Http.GetAsync(release.ExeUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(NewExePath);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total > 0) progress?.Report((double)done / total.Value);
            }
        }

        if (release.ExeSha256 is not null)
        {
            await using var file = File.OpenRead(NewExePath);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
            if (!actual.Equals(release.ExeSha256, StringComparison.OrdinalIgnoreCase))
            {
                file.Close();
                File.Delete(NewExePath);
                throw new InvalidDataException("Le fichier téléchargé est corrompu. Réessaie plus tard.");
            }
        }

        // Windows permet de renommer un exe en cours d'exécution : l'ancien devient PcRemote.old.exe
        // (supprimé au prochain lancement) et le nouveau prend sa place.
        File.Move(ExePath, OldExePath, overwrite: true);
        try { File.Move(NewExePath, ExePath); }
        catch { File.Move(OldExePath, ExePath); throw; }

        Process.Start(new ProcessStartInfo(ExePath, AfterUpdateArgument) { UseShellExecute = false });
    }

    /// <summary>Au démarrage : supprime l'ancienne version laissée par une mise à jour.</summary>
    public static void CleanUp()
    {
        foreach (var path in new[] { OldExePath, NewExePath })
            try { if (File.Exists(path)) File.Delete(path); } catch { /* encore verrouillé : ce sera pour la prochaine fois */ }
    }

    public static void OpenReleasePage(ReleaseInfo? release) =>
        Process.Start(new ProcessStartInfo(release?.PageUrl ?? $"https://github.com/{Repository}/releases/latest") { UseShellExecute = true });

    private static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (tag is null || !Version.TryParse(tag.TrimStart('v', 'V'), out var parsed)) return false;
        version = Normalize(parsed);
        return true;
    }

    /// <summary>Compare sur 3 nombres (1.2.0 == 1.2.0.0).</summary>
    private static Version Normalize(Version v) => new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PcRemote", CurrentVersionString()));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;

        static string CurrentVersionString() => Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
