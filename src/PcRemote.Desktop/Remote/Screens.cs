using PcRemote.Desktop.Apps;

namespace PcRemote.Desktop.Remote;

/// <summary>Les écrans envoyés au téléphone. Le téléphone affiche celui qu'on lui donne.</summary>
public static class Screens
{
    public const string Font = "/fonts/JosefinSlab-Bold.ttf";

    private static object Theme() => Ui.Theme(font: Font);

    /// <summary>Toutes les applications pilotables, dans l'ordre de la zone « Applications ».</summary>
    public static readonly IReadOnlyList<RemoteApp> AllApps = AppCatalog.All.Select(a => a.App).ToList();

    /// <summary>Application affichée sur le téléphone (réglage du PC) ; toutes par défaut.</summary>
    public static Func<RemoteApp, bool> IsVisible { get; set; } = _ => true;

    private static object[] Home_Apps()
    {
        var tiles = AllApps.Where(IsVisible).Select(a => a.Tile()).ToArray();
        return tiles.Length == 0 ? [] : [Ui.Apps(L.T("remote.apps"), tiles)];
    }

    /// <summary>Écran principal.</summary>
    public static object Home() => Ui.Screen(
        id: "home",
        title: "PC Remote",
        theme: Theme(),
        [
            Ui.Group(L.T("remote.volume"), icon: "volume",
                Ui.Button("volume.down", L.T("remote.volumeDown"), icon: "−", repeat: true),
                Ui.Button("volume.up", L.T("remote.volumeUp"), icon: "+", repeat: true)),
            Ui.Button("windows.open", L.T("remote.windows"), svg: "windows", style: "wide"),
            Ui.Button("trackpad.open", L.T("remote.trackpad"), svg: "trackpad", style: "wide"),
            .. Home_Apps(),
        ]);

    /// <summary>Choix d'une fenêtre : la grille est affichée sur le PC, le téléphone sert de croix directionnelle.</summary>
    public static object WindowPicker() => Ui.Screen(
        id: "window-picker",
        title: L.T("picker.title"),
        theme: Theme(),
        Ui.DPad(up: "picker.up", down: "picker.down", left: "picker.left", right: "picker.right", ok: "picker.ok"),
        Ui.Button("picker.cancel", L.T("remote.cancel"), svg: "close", style: "wide"));

    /// <summary>Trackpad : grande zone tactile pour piloter la souris, avec les boutons de la souris en dessous.</summary>
    public static object Trackpad() => Ui.Screen(
        id: "trackpad",
        title: L.T("remote.trackpad"),
        theme: Theme(),
        Ui.Trackpad(),
        Ui.Button("home", L.T("remote.back"), svg: "back", style: "wide"));
}
