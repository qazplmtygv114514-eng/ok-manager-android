using System.Runtime.InteropServices;

namespace ScriptManager.Win32;

/// <summary>
/// Mutes or unmutes this process's audio, the way the Windows volume mixer does, on every playback device. The Child
/// Session preview's RDP control plays the session's sound inside this process, so this mutes the Child Session
/// instantly, without the reconnect that changing RDP's own audio setting needs.
/// Audio sessions appear only when sound starts, so the wanted state is reapplied every second.
/// </summary>
public sealed class ProcessAudioMuter : IDisposable
{
    private readonly object _lock = new();
    private readonly System.Threading.Timer _timer;
    private readonly uint _processId = (uint)Environment.ProcessId;
    private bool _muted;
    private bool _disposed;

    public ProcessAudioMuter(bool muted)
    {
        _muted = muted;
        _timer = new System.Threading.Timer(_ => Apply(), null, 0, 1000);
    }

    public bool IsMuted
    {
        get { lock (_lock) return _muted; }
    }

    /// <summary>Sets the wanted state and applies it now, on a background thread.</summary>
    public void SetMuted(bool muted)
    {
        lock (_lock)
        {
            if (_disposed || _muted == muted) return;
            _muted = muted;
        }
        ThreadPool.QueueUserWorkItem(_ => Apply());
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _timer.Dispose();
    }

    private void Apply()
    {
        bool muted;
        lock (_lock)
        {
            if (_disposed) return;
            muted = _muted;
        }

        // Runs on thread-pool (MTA) threads; one pass at a time.
        if (!Monitor.TryEnter(_timer)) return;
        try
        {
            ApplyToAllDevices(muted);
        }
        catch
        {
            // No audio service or device: nothing to mute.
        }
        finally
        {
            Monitor.Exit(_timer);
        }
    }

    private void ApplyToAllDevices(bool muted)
    {
        var context = Guid.Empty;
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        try
        {
            if (enumerator.EnumAudioEndpoints(EDataFlowRender, DeviceStateActive, out var devices) != 0 || devices is null)
                return;
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                if (devices.Item(i, out var device) != 0 || device is null)
                    continue;
                try
                {
                    var iid = typeof(IAudioSessionManager2).GUID;
                    if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var managerObject) != 0
                        || managerObject is not IAudioSessionManager2 manager)
                        continue;
                    try
                    {
                        // The process's default session, created here if no sound has played yet, so the first
                        // sound after hiding the preview is already muted.
                        if (manager.GetSimpleAudioVolume(IntPtr.Zero, 0, out var defaultVolume) == 0 && defaultVolume is not null)
                        {
                            SetMute(defaultVolume, muted, ref context);
                            Marshal.ReleaseComObject(defaultVolume);
                        }

                        if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions is null)
                            continue;
                        try
                        {
                            sessions.GetCount(out var sessionCount);
                            for (var s = 0; s < sessionCount; s++)
                            {
                                if (sessions.GetSession(s, out var sessionObject) != 0 || sessionObject is null)
                                    continue;
                                try
                                {
                                    if (sessionObject is IAudioSessionControl2 control
                                        && control.GetProcessId(out var pid) == 0
                                        && pid == _processId
                                        && sessionObject is ISimpleAudioVolume volume)
                                    {
                                        SetMute(volume, muted, ref context);
                                    }
                                }
                                finally
                                {
                                    Marshal.ReleaseComObject(sessionObject);
                                }
                            }
                        }
                        finally
                        {
                            Marshal.ReleaseComObject(sessions);
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(manager);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            Marshal.ReleaseComObject(devices);
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    private static void SetMute(ISimpleAudioVolume volume, bool muted, ref Guid context)
    {
        if (volume.GetMute(out var current) == 0 && (current != 0) == muted)
            return;
        volume.SetMute(muted ? 1 : 0, ref context);
    }

    private const int EDataFlowRender = 0;
    private const uint DeviceStateActive = 0x1;
    private const uint ClsCtxAll = 0x17;

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection? devices);
        // Remaining methods are not called.
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        // IAudioSessionManager
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, uint streamFlags, [MarshalAs(UnmanagedType.IUnknown)] out object? control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, uint crossProcessSession, out ISimpleAudioVolume? volume);
        // IAudioSessionManager2
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator? sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object? session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, ref Guid context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint processId);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }
}
