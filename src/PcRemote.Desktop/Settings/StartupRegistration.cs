using Microsoft.Win32;

namespace PcRemote.Desktop.Settings;

/// <summary>Lancement de PC Remote à l'ouverture de la session Windows (clé « Run » de l'utilisateur, sans droits admin).</summary>
public static class StartupRegistration
{
    /// <summary>Argument passé au lancement automatique : PC Remote démarre caché, près de l'horloge.</summary>
    public const string StartupArgument = "--startup";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "PcRemote";

    private static string Command => $"\"{Environment.ProcessPath}\" {StartupArgument}";

    /// <summary>Inscrit (ou retire) l'exe actuel. Réécrit à chaque lancement : suit l'exe s'il a été déplacé.</summary>
    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            if (key.GetValue(ValueName) as string != Command) key.SetValue(ValueName, Command);
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName);
        }
    }
}
