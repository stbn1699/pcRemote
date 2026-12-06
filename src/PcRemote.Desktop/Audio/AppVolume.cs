using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PcRemote.Desktop.Audio;

/// <summary>
/// Volume d'une application dans le mélangeur de Windows (API Core Audio), sans toucher au volume général
/// et sans mettre l'application au premier plan.
/// </summary>
public static class AppVolume
{
    private static readonly object Gate = new();

    /// <summary>Volume actuel (0-100) des programmes dont le nom correspond, ou null s'ils n'ont pas de son ouvert.</summary>
    public static int? Get(Func<string, bool> processMatches)
    {
        lock (Gate)
        {
            int? volume = null;
            ForEachSession(processMatches, v =>
            {
                Marshal.ThrowExceptionForHR(v.GetMasterVolume(out var level));
                volume = Math.Max(volume ?? 0, (int)Math.Round(level * 100));
            });
            return volume;
        }
    }

    /// <summary>
    /// Ajoute <paramref name="delta"/> points au volume des programmes dont le nom correspond (négatif pour baisser).
    /// Retourne le nouveau volume, ou null si aucun son de ces programmes n'est ouvert.
    /// </summary>
    public static int? Change(Func<string, bool> processMatches, int delta)
    {
        lock (Gate)
        {
            var current = Get(processMatches);
            if (current is null) return null;
            var target = Math.Clamp(current.Value + delta, 0, 100);
            ForEachSession(processMatches, v =>
            {
                var ctx = Guid.Empty;
                Marshal.ThrowExceptionForHR(v.SetMasterVolume(target / 100f, ref ctx));
            });
            return target;
        }
    }

    /// <summary>
    /// Sessions audio des programmes dont le nom correspond, sur toutes les sorties actives
    /// (une application de musique peut jouer sur une autre sortie que celle par défaut).
    /// </summary>
    private static void ForEachSession(Func<string, bool> processMatches, Action<ISimpleAudioVolume> action)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        IMMDeviceCollection? devices = null;
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceStateActive, out devices));
            Marshal.ThrowExceptionForHR(devices.GetCount(out var deviceCount));
            var names = new Dictionary<uint, string?>();
            for (var d = 0; d < deviceCount; d++)
            {
                if (devices.Item(d, out var device) != 0) continue;
                try { ForEachSession(device, processMatches, names, action); }
                finally { Marshal.ReleaseComObject(device); }
            }
        }
        finally
        {
            if (devices is not null) Marshal.ReleaseComObject(devices);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static void ForEachSession(IMMDevice device, Func<string, bool> processMatches, Dictionary<uint, string?> names, Action<ISimpleAudioVolume> action)
    {
        IAudioSessionManager2? manager = null;
        IAudioSessionEnumerator? sessions = null;
        try
        {
            var iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, ClsCtx.All, IntPtr.Zero, out var obj) != 0) return;
            manager = (IAudioSessionManager2)obj;
            if (manager.GetSessionEnumerator(out sessions) != 0 || sessions.GetCount(out var count) != 0) return;

            for (var i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var session) != 0) continue;
                try
                {
                    if (session is not IAudioSessionControl2 control || control.GetProcessId(out var pid) != 0 || pid == 0) continue;
                    if (!names.TryGetValue(pid, out var name)) names[pid] = name = ProcessName(pid);
                    if (name is null || !processMatches(name)) continue;
                    action((ISimpleAudioVolume)session);
                }
                finally { Marshal.ReleaseComObject(session); }
            }
        }
        finally
        {
            if (sessions is not null) Marshal.ReleaseComObject(sessions);
            if (manager is not null) Marshal.ReleaseComObject(manager);
        }
    }


    private static string? ProcessName(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return null; }
    }

    // ---- Interop Core Audio -------------------------------------------------

    private enum EDataFlow { Render = 0 }
    private const int DeviceStateActive = 1;
    private static class ClsCtx { public const int All = 0x17; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, ref Guid ctx);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, ref Guid ctx);
        [PreserveSig] int GetGroupingParam(out Guid param);
        [PreserveSig] int SetGroupingParam(ref Guid param, ref Guid ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, ref Guid ctx);
        [PreserveSig] int GetMute(out int mute);
    }
}
