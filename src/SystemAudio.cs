using System.Runtime.InteropServices;

namespace SeeMe;

/// Mutes and restores Windows' playback devices (the "system sound") through Core Audio.
/// Only devices that were audible are muted, and only those are given back, so a device
/// you had muted yourself stays muted.
internal static class SystemAudio
{
    const int ERender = 0, DeviceStateActive = 1, ClsctxAll = 23;
    static readonly Guid IidEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
    static Guid _ctx = new("6A1C0E5E-8D0B-4F5B-9C3E-A12C0D7E5A11");   // marks our own changes

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // every active playback device: (id, its volume control)
    static void ForEachOutput(Action<string, IAudioEndpointVolume> act)
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            if (en.EnumAudioEndpoints(ERender, DeviceStateActive, out var list) < 0) return;
            try
            {
                list.GetCount(out uint n);
                for (uint i = 0; i < n; i++)
                {
                    if (list.Item(i, out var dev) < 0) continue;
                    try
                    {
                        var iid = IidEndpointVolume;
                        if (dev.GetId(out string id) < 0 || dev.Activate(ref iid, ClsctxAll, IntPtr.Zero, out object o) < 0) continue;
                        var vol = (IAudioEndpointVolume)o;
                        try { act(id, vol); } finally { Marshal.ReleaseComObject(vol); }
                    }
                    finally { Marshal.ReleaseComObject(dev); }
                }
            }
            finally { Marshal.ReleaseComObject(list); }
        }
        finally { Marshal.ReleaseComObject(en); }
    }

    /// Mutes every playback device that is currently audible; returns the ones it muted.
    public static List<string> MuteAll()
    {
        var muted = new List<string>();
        ForEachOutput((id, vol) =>
        {
            if (vol.GetMute(out bool m) >= 0 && !m && vol.SetMute(true, ref _ctx) >= 0) muted.Add(id);
        });
        return muted;
    }

    /// Unmutes exactly these devices (those still connected); returns how many.
    public static int Unmute(IReadOnlyCollection<string> ids)
    {
        int n = 0;
        ForEachOutput((id, vol) =>
        {
            if (ids.Contains(id) && vol.SetMute(false, ref _ctx) >= 0) n++;
        });
        return n;
    }

    /// (device id, muted) for every active playback device — for checks and tests.
    public static List<(string id, bool muted)> State()
    {
        var s = new List<(string, bool)>();
        ForEachOutput((id, vol) => { vol.GetMute(out bool m); s.Add((id, m)); });
        return s;
    }
}
