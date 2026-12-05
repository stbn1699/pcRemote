using System.Windows.Threading;
using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.WindowSwitcher;

/// <summary>
/// Sélecteur de fenêtre : « Changer de fenêtre » sur le téléphone affiche la grille sur le PC
/// et passe le téléphone en croix directionnelle ; OK met la fenêtre choisie au premier plan.
/// </summary>
public sealed class WindowPicker
{
    private const int MaxWindows = 15;

    private readonly RemoteHub _hub;
    private readonly Dispatcher _ui;
    private WindowPickerOverlay? _overlay;

    public WindowPicker(RemoteHub hub, Dispatcher ui)
    {
        _hub = hub;
        _ui = ui;
        hub.Register("windows.open", () => OnUi(Open));
        hub.Register("picker.up", () => OnUi(() => _overlay?.Move(0, -1)));
        hub.Register("picker.down", () => OnUi(() => _overlay?.Move(0, 1)));
        hub.Register("picker.left", () => OnUi(() => _overlay?.Move(-1, 0)));
        hub.Register("picker.right", () => OnUi(() => _overlay?.Move(1, 0)));
        hub.Register("picker.ok", () => OnUi(Confirm));
        hub.Register("picker.cancel", () => OnUi(Close));
    }

    private void OnUi(Action action) => _ui.Invoke(action);

    private void Open()
    {
        if (_overlay is not null) return;
        _overlay = new WindowPickerOverlay(WindowList.Get(MaxWindows));
        _overlay.Confirmed += Confirm;
        _overlay.Cancelled += Close;
        _overlay.Show();
        WindowList.Activate(new System.Windows.Interop.WindowInteropHelper(_overlay).Handle); // pour les flèches du clavier du PC
        _ = _hub.ShowScreenAsync(Screens.WindowPicker());
    }

    private void Confirm()
    {
        // On active la fenêtre choisie pendant que la grille (au premier plan) est encore là : Windows l'autorise plus facilement.
        if (_overlay?.Selected is { } selected) WindowList.Activate(selected.Handle);
        Close();
    }

    private void Close()
    {
        _overlay?.Close();
        _overlay = null;
        _ = _hub.ShowScreenAsync(Screens.Home());
    }
}
