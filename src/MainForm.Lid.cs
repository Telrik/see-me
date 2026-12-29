using System.Runtime.InteropServices;

namespace SeeMe;

public sealed partial class MainForm
{
    static readonly Guid LidSwitchGuid = new("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3");   // GUID_LIDSWITCH_STATE_CHANGE
    [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);
    const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;

    IntPtr _lidNotify;
    int _lidOpen = -1;               // -1 = not reported yet, 0 = closed, 1 = open

    bool _lidStopped;                // we let go of the camera because the lid shut
    static string LidMutedFile => AppPaths.File("lid_muted.txt");
    static string LidPausedFile => AppPaths.File("lid_paused.txt");   // exists while media is paused for a shut lid

    void RegisterLid()
    {
        var g = LidSwitchGuid;
        _lidNotify = RegisterPowerSettingNotification(Handle, ref g, 0);   // 0 = notify this window
    }

    void UnregisterLid()
    {
        if (_lidNotify == IntPtr.Zero) return;
        UnregisterPowerSettingNotification(_lidNotify);
        _lidNotify = IntPtr.Zero;
    }

    void OnPowerBroadcast(ref Message m)
    {
        if ((int)m.WParam != PBT_POWERSETTINGCHANGE || m.LParam == IntPtr.Zero) return;
        if (Marshal.PtrToStructure<Guid>(m.LParam) != LidSwitchGuid || Marshal.ReadInt32(m.LParam, 16) < 4) return;
        OnLid(Marshal.ReadInt32(m.LParam, 20) != 0);
    }

    void OnLid(bool open)
    {
        int prev = _lidOpen;
        _lidOpen = open ? 1 : 0;
        if (prev == _lidOpen) return;

        if (!open && _running)
        {
            if (prev >= 0 && _autoMedia.Checked)
            {
                bool playing = MediaStatus().playing;
                bool justStopped = !playing && (DateTime.UtcNow - _lastPlayingUtc).TotalMilliseconds < 3000;
                if (justStopped && !_policy.Paused) _mediaLog.Add("Lid closed — media stopped", SideColor);
                if (playing || justStopped || _policy.Paused)
                {
                    _policy.MarkPaused();
                    if (playing) MediaPause(lid: true);
                    try { File.WriteAllText(LidPausedFile, ""); } catch { }   // so a restart still resumes it
                }
            }

            StopCapture();
            _lidStopped = true;
            SetToggleVisual(true);
            _log.Add("Lid closed — camera paused", OffColor);
            _video.Placeholder = "Lid closed — camera paused";
            _video.Invalidate();
        }
        else if (open)
        {
            if (File.Exists(LidPausedFile))
            {
                try { File.Delete(LidPausedFile); } catch { }
                _policy.MarkPaused();   // ours to resume once the camera sees you
            }
            if (_lidStopped) _ = ResumeCameraAfterLidAsync();
        }

        try
        {
            if (!open)
            {
                if (prev < 0 || !_prefs.MuteOnLidClose) return;
                var muted = SystemAudio.MuteAll();
                if (muted.Count == 0) return;
                File.AppendAllLines(LidMutedFile, muted);
                _log.Add("Lid closed — sound muted", SideColor);
            }
            else if (File.Exists(LidMutedFile))
            {
                var ids = File.ReadAllLines(LidMutedFile).Where(s => s.Length > 0).ToHashSet();
                File.Delete(LidMutedFile);
                if (SystemAudio.Unmute(ids) > 0) _log.Add("Lid opened — sound back on", WatchColor);
            }
        }
        catch { }
    }

    async Task ResumeCameraAfterLidAsync()
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(attempt == 0 ? 1500 : 3000);
            if (IsDisposed || !_lidStopped || _running || _lidOpen != 1 || _cameraBox.SelectedIndex < 0) return;
            _video.Placeholder = "Starting camera…";
            _video.Invalidate();
            if (IsDisposed || _lifetime.IsCancellationRequested) return;
            await StartCaptureAsync(_cameraBox.SelectedIndex, fallback: attempt == 3);
            if (_running) { _log.Add("Lid opened — camera back on", WatchColor); return; }
        }
    }
}
