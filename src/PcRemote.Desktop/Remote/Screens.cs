using PcRemote.Desktop.Apps;

namespace PcRemote.Desktop.Remote;

/// <summary>Les écrans envoyés au téléphone. Le téléphone affiche celui qu'on lui donne.</summary>
public static class Screens
{
    public const string Font = "/fonts/JosefinSlab-Bold.ttf";

    private static object Theme() => Ui.Theme(font: Font);

    /// <summary>Écran principal.</summary>
    public static object Home() => Ui.Screen(
        id: "home",
        title: "PC Remote",
        theme: Theme(),
        Ui.Group("Volume", icon: "volume",
            Ui.Button("volume.down", "Baisser le volume", icon: "−", repeat: true),
            Ui.Button("volume.up", "Monter le volume", icon: "+", repeat: true)),
        Ui.Button("windows.open", "Changer de fenêtre", svg: "windows", style: "wide"),
        Ui.Button("trackpad.open", "Trackpad", svg: "trackpad", style: "wide"),
        Ui.Apps("Applications",
            YouTubeRemote.App.Tile()));

    /// <summary>Choix d'une fenêtre : la grille est affichée sur le PC, le téléphone sert de croix directionnelle.</summary>
    public static object WindowPicker() => Ui.Screen(
        id: "window-picker",
        title: "Choisir une fenêtre",
        theme: Theme(),
        Ui.DPad(up: "picker.up", down: "picker.down", left: "picker.left", right: "picker.right", ok: "picker.ok"),
        Ui.Button("picker.cancel", "Annuler", svg: "close", style: "wide"));

    /// <summary>Trackpad : grande zone tactile pour piloter la souris, avec les boutons de la souris en dessous.</summary>
    public static object Trackpad() => Ui.Screen(
        id: "trackpad",
        title: "Trackpad",
        theme: Theme(),
        Ui.Trackpad(),
        Ui.Button("home", "Retour", svg: "back", style: "wide"));
}
