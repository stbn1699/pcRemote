using System.Collections.Concurrent;
using System.Text.Json;
using PcRemote.Desktop.Remote;

namespace PcRemote.Desktop.Input;

/// <summary>
/// Trackpad : le téléphone devient un pavé tactile (déplacement, clics, glisser-déposer, défilement).
/// Les gestes sont interprétés par le téléphone, qui envoie des messages « mouse » simples :
/// { op: "move", dx, dy } · { op: "down" | "up" | "click", button, count } · { op: "scroll", delta }.
/// </summary>
public sealed class Trackpad
{
    private const int MaxMove = 2000, MaxScroll = 10 * Mouse.WheelNotch;

    private readonly RemoteHub _hub;
    private readonly ConcurrentDictionary<MouseButton, byte> _held = new();

    public Trackpad(RemoteHub hub)
    {
        _hub = hub;
        hub.Register("trackpad.open", () => _ = _hub.ShowScreenAsync(Screens.Trackpad()));
        hub.RegisterMessage("mouse", Handle);
        // Un téléphone qui se déconnecte en plein glisser-déposer ne doit pas laisser un bouton enfoncé.
        hub.ClientsChanged += _ => ReleaseAll();
    }

    private void Handle(JsonElement message)
    {
        var op = message.TryGetProperty("op", out var o) ? o.GetString() : null;
        var button = (message.TryGetProperty("button", out var b) ? b.GetString() : null) switch
        {
            "right" => MouseButton.Right,
            "middle" => MouseButton.Middle,
            _ => MouseButton.Left,
        };

        switch (op)
        {
            case "move":
                Mouse.Move(Int(message, "dx", MaxMove), Int(message, "dy", MaxMove));
                break;
            case "down":
                if (_held.TryAdd(button, 0)) Mouse.Down(button);
                break;
            case "up":
                if (_held.TryRemove(button, out _)) Mouse.Up(button);
                break;
            case "click":
                Mouse.Click(button, Int(message, "count", 2) == 2 ? 2 : 1);
                break;
            case "scroll":
                Mouse.Scroll(Int(message, "delta", MaxScroll));
                break;
        }
    }

    private void ReleaseAll()
    {
        foreach (var button in _held.Keys)
            if (_held.TryRemove(button, out _)) Mouse.Up(button);
    }

    private static int Int(JsonElement message, string name, int max) =>
        message.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)
            ? (int)Math.Clamp(Math.Round(d), -max, max)
            : 0;
}
