using System.IO;
using Microsoft.Win32;

namespace PcRemote.Desktop.Apps;

/// <summary>Savoir si une application est installée sur le PC.</summary>
public static class Installation
{
    /// <summary>
    /// Le lien de l'application (ex. "tidal", "spotify") est enregistré dans Windows et le programme qui l'ouvre existe :
    /// installateur classique, ou application du Microsoft Store. (Une désinstallation laisse parfois le lien sans programme.)
    /// </summary>
    public static bool HasProtocol(string scheme)
    {
        try
        {
            using (var command = Registry.ClassesRoot.OpenSubKey($@"{scheme}\shell\open\command"))
                if (command?.GetValue(null) is string line && Executable(line) is { } exe && File.Exists(exe)) return true;
            using var store = Registry.CurrentUser.OpenSubKey(
                $@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PackageRepository\Extensions\windows.protocol\{scheme}");
            return store is not null && store.SubKeyCount + store.ValueCount > 0;
        }
        catch { return false; }
    }

    /// <summary>Programme d'une ligne de commande : "C:\...pp.exe" "%1" → C:\...pp.exe.</summary>
    private static string? Executable(string commandLine)
    {
        var line = Environment.ExpandEnvironmentVariables(commandLine.Trim());
        if (line.StartsWith('"')) return line.IndexOf('"', 1) is > 1 and var end ? line[1..end] : null;
        var exe = line.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? line[..(exe + 4)] : null;
    }

    /// <summary>Un de ces fichiers existe (variables d'environnement acceptées, ex. %APPDATA%\Spotify\Spotify.exe).</summary>
    public static bool HasFile(params string[] paths) =>
        paths.Any(p => File.Exists(Environment.ExpandEnvironmentVariables(p)));
}
