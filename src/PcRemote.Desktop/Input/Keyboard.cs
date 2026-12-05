using static PcRemote.Desktop.Input.NativeInput;

namespace PcRemote.Desktop.Input;

/// <summary>Simule des appuis clavier et des clics souris, envoyés à la fenêtre au premier plan.</summary>
public static class Keyboard
{
    public const ushort Enter = 0x0D, Shift = 0x10, Control = 0x11, Escape = 0x1B, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Delete = 0x2E;

    /// <summary>Touche d'une lettre ou d'un chiffre (ex. 'F').</summary>
    public static ushort Key(char c) => char.ToUpperInvariant(c);

    /// <summary>Appuie puis relâche une touche, avec d'éventuelles touches de modification (ex. Maj + N).</summary>
    public static void Press(ushort key, params ushort[] modifiers)
    {
        var inputs = new List<INPUT>();
        foreach (var m in modifiers) inputs.Add(KeyInput(m, up: false));
        inputs.Add(KeyInput(key, up: false));
        inputs.Add(KeyInput(key, up: true));
        foreach (var m in modifiers.Reverse()) inputs.Add(KeyInput(m, up: true));
        Send(inputs.ToArray());
    }

    /// <summary>Tape un texte tel quel (caractères Unicode, indépendant de la disposition du clavier).</summary>
    public static void Type(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var c in text)
        {
            inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE } } });
            inputs.Add(new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } } });
        }
        Send(inputs.ToArray());
    }

    /// <summary>Clic gauche à une position de l'écran (pixels physiques) ; le curseur revient ensuite à sa place.</summary>
    public static void Click(int x, int y)
    {
        GetCursorPos(out var previous);
        SetCursorPos(x, y);
        Send(NativeInput.Mouse(MOUSEEVENTF_LEFTDOWN), NativeInput.Mouse(MOUSEEVENTF_LEFTUP));
        SetCursorPos(previous.X, previous.Y);
    }

    private static INPUT KeyInput(ushort vk, bool up)
    {
        var flags = IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0u;
        if (up) flags |= KEYEVENTF_KEYUP;
        return new INPUT { type = INPUT_KEYBOARD, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = (ushort)MapVirtualKey(vk, 0), dwFlags = flags } } };
    }

    // Flèches, Inser, Suppr... : touches "étendues" (sinon Windows les confond avec le pavé numérique).
    private static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x2E;
}
