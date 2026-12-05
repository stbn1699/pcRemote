using System.Runtime.InteropServices;

namespace PcRemote.Desktop.Audio;

/// <summary>
/// Volume principal de la sortie audio par défaut de Windows (API Core Audio).
/// On relit le périphérique par défaut à chaque appel pour suivre les changements de sortie (casque, enceintes...).
/// </summary>
public static class SystemVolume
{
    private static readonly object Gate = new();

    /// <summary>Volume actuel, de 0 à 100.</summary>
    public static int Get()
    {
        lock (Gate)
        {
            var endpoint = GetEndpoint();
            try
            {
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var level));
                return (int)Math.Round(level * 100);
            }
            finally { Marshal.ReleaseComObject(endpoint); }
        }
    }

    /// <summary>Ajoute <paramref name="delta"/> points au volume (négatif pour baisser). Retourne le nouveau volume.</summary>
    public static int Change(int delta)
    {
        lock (Gate)
        {
            var endpoint = GetEndpoint();
            try
            {
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var level));
                var target = Math.Clamp((int)Math.Round(level * 100) + delta, 0, 100);
                var ctx = Guid.Empty;
                Marshal.ThrowExceptionForHR(endpoint.SetMasterVolumeLevelScalar(target / 100f, ref ctx));
                return target;
            }
            finally { Marshal.ReleaseComObject(endpoint); }
        }
    }

    private static IAudioEndpointVolume GetEndpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device));
            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                Marshal.ThrowExceptionForHR(device.Activate(ref iid, ClsCtx.All, IntPtr.Zero, out var obj));
                return (IAudioEndpointVolume)obj;
            }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    // ---- Interop Core Audio -------------------------------------------------

    private enum EDataFlow { Render = 0 }
    private enum ERole { Multimedia = 1 }
    private static class ClsCtx { public const int All = 0x17; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    }
}
