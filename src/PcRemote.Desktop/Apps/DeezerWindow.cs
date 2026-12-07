using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcRemote.Desktop.Apps;

/// <summary>
/// Lecture de la fenêtre de Deezer, qui reste derrière les autres : Deezer n'a aucune commande pour lancer un titre
/// (son lien ouvre seulement la page) et n'est pas lisible par l'accessibilité de Windows. On capture donc la fenêtre
/// sans l'afficher, on y repère le bouton violet « Écouter » et on lui envoie un clic, sans lui donner le focus.
/// </summary>
internal static class DeezerWindow
{
    /// <summary>Violet de Deezer (#A238FF), avec un peu de marge pour le survol et l'anticrénelage.</summary>
    private static bool IsPurple(byte r, byte g, byte b) => Math.Abs(r - 162) <= 38 && Math.Abs(g - 56) <= 45 && b >= 205;

    /// <summary>Hauteur de la barre de lecture en bas de la fenêtre (pochette, boutons, progression).</summary>
    private const int PlayerBarHeight = 100;

    public static IntPtr Find()
    {
        var processes = Process.GetProcessesByName("Deezer");
        try { return processes.Select(p => p.MainWindowHandle).FirstOrDefault(h => h != IntPtr.Zero); }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    /// <summary>
    /// Fenêtre réduite : on la rouvre tout au fond, derrière les autres (une fenêtre réduite ne se dessine pas).
    /// Retourne true si elle était réduite, pour la remettre dans la barre des tâches ensuite.
    /// </summary>
    public static bool RestoreBehind(IntPtr hwnd)
    {
        if (!IsIconic(hwnd)) return false;
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        return true;
    }

    public static void Minimize(IntPtr hwnd) => ShowWindow(hwnd, SW_SHOWMINNOACTIVE);

    /// <summary>
    /// Bouton lecture de la page d'un titre ou d'un album, au-dessus de la barre de lecture : pastille violette « Écouter » /
    /// « Reprendre » (titre) ou rond violet (album).
    /// </summary>
    public static (int X, int Y)? FindPageButton(IntPtr hwnd) =>
        Capture(hwnd) is { } img
            ? FindPurple(img, b => b.Top >= 90 && b.Bottom < img.Height - PlayerBarHeight && b.Height is >= 36 and <= 80
                                   && (b.Width is >= 70 and <= 400 && b.Width > b.Height * 3 / 2 || Math.Abs(b.Width - b.Height) <= 6))
            : null;

    /// <summary>Bouton lecture / pause de la barre de lecture : un rond violet en bas de la fenêtre.</summary>
    public static (int X, int Y)? FindPlayerButton(IntPtr hwnd) =>
        Capture(hwnd) is { } img
            ? FindPurple(img, b => b.Top >= img.Height - PlayerBarHeight
                                   && b.Width is >= 20 and <= 70 && b.Height is >= 20 and <= 70 && Math.Abs(b.Width - b.Height) <= 6)
            : null;

    // ---- Volume de Deezer ---------------------------------------------------
    // Le réglage de Deezer (et pas le mélangeur de Windows : à 0 dans Deezer, monter le mélangeur ne sert à rien) :
    // un clic sur le haut-parleur, en bas à droite, ouvre une bulle avec une glissière ; un clic dessus règle le volume.

    // Positions dans la barre de lecture, par rapport au coin en bas à droite (en pixels à 100 %, multipliés par l'échelle de l'écran).
    private const int SpeakerFromRight = 82, SpeakerFromBottom = 40;                    // haut-parleur
    private const int SliderFromBottom = 81, SliderLeftFromRight = 230, SliderRightFromRight = 22; // glissière de la bulle

    private readonly record struct Slider(int Left, int Right, int Y, int Level);

    /// <summary>Règle le volume de Deezer (0-100) à partir de l'actuel ; retourne le nouveau, ou null si la glissière est introuvable.</summary>
    public static int? ChangeVolume(IntPtr hwnd, Func<int, int> target)
    {
        var scale = Scale(hwnd);
        if (Capture(hwnd) is not { } img) return null;
        if (ReadSlider(img, scale) is not { } slider)
        {
            var muted = IsSpeakerMuted(img, scale);
            int x = img.Width - (int)(SpeakerFromRight * scale), y = img.Height - (int)(SpeakerFromBottom * scale);
            // Le clic coupe ou remet le son : son coupé, il le remet ; sinon un second clic le remet.
            Click(hwnd, x, y);
            if (!muted) { Thread.Sleep(120); Click(hwnd, x, y); }
            Thread.Sleep(350);
            if (Capture(hwnd) is not { } opened || ReadSlider(opened, scale) is not { } found) return null;
            slider = found;
        }
        var level = Math.Clamp(target(slider.Level), 0, 100);
        Click(hwnd, slider.Left + (int)Math.Round((slider.Right - slider.Left) * level / 100.0), slider.Y);
        return level;
    }

    /// <summary>Haut-parleur barré, violet : son coupé dans Deezer.</summary>
    private static bool IsSpeakerMuted(Image img, double scale)
    {
        int cx = img.Width - (int)(SpeakerFromRight * scale), cy = img.Height - (int)(SpeakerFromBottom * scale), r = (int)(14 * scale), count = 0;
        for (var y = Math.Max(0, cy - r); y < Math.Min(img.Height, cy + r); y++)
            for (var x = Math.Max(0, cx - r); x < Math.Min(img.Width, cx + r); x++)
                if (IsPurple(img, x, y)) count++;
        return count > 15;
    }

    /// <summary>
    /// Glissière de la bulle de volume, si la bulle est ouverte : un trait fin, violet jusqu'au curseur puis gris.
    /// Le niveau est la fin du violet.
    /// </summary>
    private static Slider? ReadSlider(Image img, double scale)
    {
        int left = img.Width - (int)Math.Round(SliderLeftFromRight * scale), right = img.Width - (int)Math.Round(SliderRightFromRight * scale);
        if (left < 0 || right <= left) return null;
        var center = img.Height - (int)Math.Round(SliderFromBottom * scale);
        for (var y = center - 2; y <= center + 2; y++)
        {
            if (y < 0 || y >= img.Height) continue;
            int track = 0, lastPurple = -1;
            for (var x = left; x <= right; x++)
            {
                if (IsPurple(img, x, y)) { track++; lastPurple = x; }
                else if (IsTrackGray(img, x, y)) track++;
            }
            if (track < (right - left) * 7 / 10) continue; // pas de trait ici : bulle fermée (le curseur en cache un peu)
            // Le violet s'arrête au bord du curseur rond : on vise son centre, une demi-largeur plus loin.
            var level = lastPurple < 0 ? 0 : (int)Math.Round((lastPurple + 6 * scale - left) * 100.0 / (right - left));
            return new Slider(left, right, y, Math.Clamp(level, 0, 100));
        }
        return null;
    }

    /// <summary>Échelle de l'écran de la fenêtre (1 à 100 %, 1,5 à 150 %...).</summary>
    private static double Scale(IntPtr hwnd) => GetDpiForWindow(hwnd) is var dpi and > 0 ? dpi / 96.0 : 1;

    private static bool IsPurple(Image img, int x, int y)
    {
        var p = (y * img.Width + x) * 4;
        return IsPurple(img.Pixels[p + 2], img.Pixels[p + 1], img.Pixels[p]);
    }

    /// <summary>Gris clair du trait de la glissière (environ #E2DFE6).</summary>
    private static bool IsTrackGray(Image img, int x, int y)
    {
        var p = (y * img.Width + x) * 4;
        byte b = img.Pixels[p], g = img.Pixels[p + 1], r = img.Pixels[p + 2];
        return r is >= 200 and <= 236 && g is >= 198 and <= 234 && b is >= 204 and <= 240 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 14;
    }

    /// <summary>Clic gauche envoyé à la fenêtre (coordonnées dans la fenêtre), sans la mettre devant.</summary>
    public static void Click(IntPtr hwnd, int x, int y)
    {
        var point = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(hwnd, WM_MOUSEMOVE, IntPtr.Zero, point);
        Thread.Sleep(40);
        PostMessage(hwnd, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, point);
        Thread.Sleep(60);
        PostMessage(hwnd, WM_LBUTTONUP, IntPtr.Zero, point);
    }

    // ---- Capture et recherche du violet -------------------------------------

    private readonly record struct Image(int Width, int Height, byte[] Pixels);
    private readonly record struct Box(int Left, int Top, int Right, int Bottom, int Count)
    {
        public int Width => Right - Left + 1;
        public int Height => Bottom - Top + 1;
    }

    /// <summary>Plus grande zone violette qui convient, et son centre.</summary>
    private static (int X, int Y)? FindPurple(Image img, Func<Box, bool> accept)
    {
        var purple = new bool[img.Width * img.Height];
        for (int i = 0, p = 0; i < purple.Length; i++, p += 4)
            purple[i] = IsPurple(img.Pixels[p + 2], img.Pixels[p + 1], img.Pixels[p]);

        Box? best = null;
        var stack = new Stack<int>();
        for (var start = 0; start < purple.Length; start++)
        {
            if (!purple[start]) continue;
            purple[start] = false;
            stack.Push(start);
            int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0, count = 0;
            while (stack.Count > 0)
            {
                var i = stack.Pop();
                int x = i % img.Width, y = i / img.Width;
                left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); count++;
                if (x > 0 && purple[i - 1]) { purple[i - 1] = false; stack.Push(i - 1); }
                if (x < img.Width - 1 && purple[i + 1]) { purple[i + 1] = false; stack.Push(i + 1); }
                if (y > 0 && purple[i - img.Width]) { purple[i - img.Width] = false; stack.Push(i - img.Width); }
                if (y < img.Height - 1 && purple[i + img.Width]) { purple[i + img.Width] = false; stack.Push(i + img.Width); }
            }
            var box = new Box(left, top, right, bottom, count);
            // Une pastille ou un rond plein (et pas un contour ou une barre de progression fine).
            if (count >= box.Width * box.Height / 2 && accept(box) && (best is null || count > best.Value.Count)) best = box;
        }
        return best is { } b ? ((b.Left + b.Right) / 2, (b.Top + b.Bottom) / 2) : null;
    }

    /// <summary>Contenu de la fenêtre, même cachée derrière d'autres (BGRA, de haut en bas).</summary>
    private static Image? Capture(IntPtr hwnd)
    {
        // En pixels réels, comme Deezer, quelle que soit la mise à l'échelle de l'écran.
        var previousDpi = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        var bitmap = IntPtr.Zero;
        try
        {
            if (!GetClientRect(hwnd, out var rect) || rect.Right < 200 || rect.Bottom < 200 || rect.Right > 8000 || rect.Bottom > 8000) return null;
            int width = rect.Right, height = rect.Bottom;
            var info = new BITMAPINFOHEADER { biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
            bitmap = CreateDIBSection(screen, ref info, 0, out var bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) return null;
            var old = SelectObject(dc, bitmap);
            var ok = PrintWindow(hwnd, dc, PW_CLIENTONLY | PW_RENDERFULLCONTENT);
            SelectObject(dc, old);
            if (!ok) return null;
            var pixels = new byte[width * height * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            return new Image(width, height, pixels);
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            DeleteDC(dc);
            ReleaseDC(IntPtr.Zero, screen);
            SetThreadDpiAwarenessContext(previousDpi);
        }
    }

    // ---- Win32 --------------------------------------------------------------

    private const uint WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
    private const int MK_LBUTTON = 0x0001;
    private const uint PW_CLIENTONLY = 0x1, PW_RENDERFULLCONTENT = 0x2;
    private const int SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7;
    private static readonly IntPtr HWND_BOTTOM = new(1);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
