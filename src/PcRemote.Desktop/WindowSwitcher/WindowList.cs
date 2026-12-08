using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PcRemote.Desktop.WindowSwitcher;

/// <summary>Une fenêtre ouverte sur le PC, telle qu'Alt+Tab la montrerait.</summary>
public sealed record OpenWindow(IntPtr Handle, string Title, ImageSource? Icon, bool IsMinimized);

/// <summary>Liste les fenêtres ouvertes et met l'une d'elles au premier plan.</summary>
public static class WindowList
{
    /// <summary>Fenêtres de premier niveau visibles, de la plus récemment utilisée à la plus ancienne.</summary>
    /// <param name="withIcons">false : ne récupère pas les icônes (plus rapide quand on ne cherche qu'un titre).</param>
    public static List<OpenWindow> Get(int max, bool withIcons = true)
    {
        var result = new List<OpenWindow>();
        var ownPid = (uint)Environment.ProcessId;

        EnumWindows((hwnd, _) =>
        {
            if (result.Count >= max) return false;
            if (!IsAltTabWindow(hwnd, ownPid)) return true;

            result.Add(new OpenWindow(hwnd, Title(hwnd), withIcons ? GetIcon(hwnd) : null, IsIconic(hwnd)));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    /// <summary>Fenêtre actuellement au premier plan.</summary>
    public static IntPtr Foreground => GetForegroundWindow();

    public static string Title(IntPtr hwnd)
    {
        var title = new StringBuilder(GetWindowTextLength(hwnd) + 1);
        GetWindowText(hwnd, title, title.Capacity);
        return title.ToString();
    }

    /// <summary>Numéro du processus qui possède la fenêtre.</summary>
    public static int ProcessId(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    /// <summary>Nom du programme qui possède la fenêtre (ex. "chrome"), ou null.</summary>
    public static string? ProcessName(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return null; }
    }

    /// <summary>
    /// Met la fenêtre au premier plan (en la restaurant si elle est réduite).
    /// Windows n'autorise ce changement que dans certains cas : on essaie plusieurs méthodes, de la plus douce à la plus forte.
    /// </summary>
    public static bool Activate(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        if (TrySetForeground(hwnd)) return true;

        // 1. Simuler l'appui sur Alt : Windows considère alors que l'app vient de recevoir une action de l'utilisateur.
        keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, 0);
        var ok = TrySetForeground(hwnd);
        keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, 0);
        if (ok) return true;

        // 2. S'attacher à la fenêtre active pour en « emprunter » le droit.
        var foregroundThread = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var currentThread = GetCurrentThreadId();
        var attached = foregroundThread != currentThread && AttachThreadInput(currentThread, foregroundThread, true);
        try { if (TrySetForeground(hwnd)) return true; }
        finally { if (attached) AttachThreadInput(currentThread, foregroundThread, false); }

        // 3. Dernier recours : le même mécanisme qu'Alt+Tab.
        SwitchToThisWindow(hwnd, true);
        return GetForegroundWindow() == hwnd;
    }

    private static bool TrySetForeground(IntPtr hwnd)
    {
        SetForegroundWindow(hwnd);
        BringWindowToTop(hwnd);
        return GetForegroundWindow() == hwnd;
    }

    private static bool IsAltTabWindow(IntPtr hwnd, uint ownPid)
    {
        if (!IsWindowVisible(hwnd) || GetWindowTextLength(hwnd) == 0) return false;

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == ownPid) return false;

        var exStyle = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;
        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0) return false;

        // Fenêtres "cachées" par Windows (autres bureaux virtuels, applis du Store en arrière-plan...)
        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;

        var className = new StringBuilder(256);
        GetClassName(hwnd, className, className.Capacity);
        return className.ToString() is not ("Progman" or "Shell_TrayWnd" or "WorkerW");
    }

    private static ImageSource? GetIcon(IntPtr hwnd)
    {
        var icon = IntPtr.Zero;
        if (SendMessageTimeout(hwnd, WM_GETICON, ICON_BIG, 0, SMTO_ABORTIFHUNG, 100, out var big) != IntPtr.Zero) icon = big;
        if (icon == IntPtr.Zero && SendMessageTimeout(hwnd, WM_GETICON, ICON_SMALL2, 0, SMTO_ABORTIFHUNG, 100, out var small) != IntPtr.Zero) icon = small;
        if (icon == IntPtr.Zero) icon = GetClassLongPtr(hwnd, GCLP_HICON);

        try
        {
            if (icon != IntPtr.Zero)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }

            // Pas d'icône fournie par la fenêtre : celle de son programme.
            GetWindowThreadProcessId(hwnd, out var pid);
            var path = Process.GetProcessById((int)pid).MainModule?.FileName;
            if (path is null) return null;
            using var exeIcon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (exeIcon is null) return null;
            var fromExe = Imaging.CreateBitmapSourceFromHIcon(exeIcon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            fromExe.Freeze();
            return fromExe;
        }
        catch { return null; }
    }

    // ---- Win32 ----

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    private const int GWL_EXSTYLE = -20, GCLP_HICON = -14;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
    private const uint GW_OWNER = 4, WM_GETICON = 0x7F, SMTO_ABORTIFHUNG = 2;
    private const int ICON_BIG = 1, ICON_SMALL2 = 2, SW_RESTORE = 9, DWMWA_CLOAKED = 14;

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetClassLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, int wParam, int lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr hwnd, bool altTab);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extraInfo);

    private const byte VK_MENU = 0x12;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
