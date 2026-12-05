using static PcRemote.Desktop.Input.NativeInput;

namespace PcRemote.Desktop.Input;

public enum MouseButton { Left, Right, Middle }

/// <summary>Simule la souris : déplacement relatif du curseur, boutons et molette.</summary>
public static class Mouse
{
    /// <summary>Un cran de molette.</summary>
    public const int WheelNotch = 120;

    /// <summary>Déplace le curseur de (dx, dy) pixels, comme une vraie souris.</summary>
    public static void Move(int dx, int dy)
    {
        if (dx != 0 || dy != 0) Send(NativeInput.Mouse(MOUSEEVENTF_MOVE, dx, dy));
    }

    public static void Down(MouseButton button) => Send(NativeInput.Mouse(Flags(button).down));

    public static void Up(MouseButton button) => Send(NativeInput.Mouse(Flags(button).up));

    /// <summary>Clic (count = 2 : double-clic).</summary>
    public static void Click(MouseButton button, int count = 1)
    {
        var (down, up) = Flags(button);
        var inputs = new List<INPUT>();
        for (var i = 0; i < count; i++) { inputs.Add(NativeInput.Mouse(down)); inputs.Add(NativeInput.Mouse(up)); }
        Send(inputs.ToArray());
    }

    /// <summary>Molette : positif = vers le haut ; <see cref="WheelNotch"/> = un cran.</summary>
    public static void Scroll(int delta)
    {
        if (delta != 0) Send(NativeInput.Mouse(MOUSEEVENTF_WHEEL, data: delta));
    }

    private static (uint down, uint up) Flags(MouseButton button) => button switch
    {
        MouseButton.Right => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP),
        MouseButton.Middle => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP),
        _ => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP),
    };
}
