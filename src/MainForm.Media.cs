using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace SeeMe;

public sealed partial class MainForm
{

    readonly MediaPolicy _policy = new();
    DateTime _lastPlayingUtc = DateTime.MinValue;
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySound(string? f, IntPtr h, uint flags);
    const uint SND_ASYNC = 0x0001, SND_FILENAME = 0x00020000, SND_NODEFAULT = 0x0002;
    static readonly string PauseWav = AppPaths.File("pause.wav");
    static readonly string ResumeWav = AppPaths.File("resume.wav");

    static void PlayWav(string path) { try { PlaySound(path, IntPtr.Zero, SND_ASYNC | SND_FILENAME | SND_NODEFAULT); } catch { } }

    static void EnsureSounds()
    {
        try { if (!File.Exists(PauseWav)) WriteWav(PauseWav, BubbleDown()); if (!File.Exists(ResumeWav)) WriteWav(ResumeWav, BubbleUp()); } catch { }
    }

    const int SR = 44100;
    static void Silence(System.Collections.Generic.List<float> b, double dur) { for (int i = 0; i < (int)(SR * dur); i++) b.Add(0f); }

    // A single soft water "bloop": pitch glides f0→f1 with a smooth bell envelope.
    // amp kept low (~0.3) so it's gentle, not loud like the old mech SFX.
    static void Bloop(System.Collections.Generic.List<float> b, double f0, double f1, double dur, double amp)
    {
        int n = (int)(SR * dur);
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double frac = i / (double)n;
            double f = f0 * Math.Pow(f1 / f0, frac);      // exponential pitch glide
            phase += 2 * Math.PI * f / SR;                // integrate phase → no clicks
            double env = Math.Sin(Math.PI * frac);        // smooth fade in/out
            double s = Math.Sin(phase) + 0.12 * Math.Sin(2 * phase);   // faint 2nd harmonic = "wet" tone
            b.Add((float)(amp * env * s));
        }
    }

    // leaving → soft descending bubbles ("blup… blup… blup")
    static float[] BubbleDown()
    {
        var b = new System.Collections.Generic.List<float>();
        Bloop(b, 620, 900, 0.09, 0.30); Silence(b, 0.05);
        Bloop(b, 460, 700, 0.10, 0.28); Silence(b, 0.05);
        Bloop(b, 320, 520, 0.12, 0.26);
        return b.ToArray();
    }

    // returning → soft ascending bubbles ("blup… blup… bloop")
    static float[] BubbleUp()
    {
        var b = new System.Collections.Generic.List<float>();
        Bloop(b, 300, 520, 0.10, 0.28); Silence(b, 0.05);
        Bloop(b, 440, 720, 0.10, 0.29); Silence(b, 0.05);
        Bloop(b, 600, 980, 0.11, 0.31);
        return b.ToArray();
    }

    static void WriteWav(string path, float[] s)
    {
        using var fs = System.IO.File.Create(path);
        using var bw = new System.IO.BinaryWriter(fs);
        int data = s.Length * 2;
        void Str(string x) => bw.Write(System.Text.Encoding.ASCII.GetBytes(x));
        Str("RIFF"); bw.Write(36 + data); Str("WAVE"); Str("fmt ");
        bw.Write(16); bw.Write((short)1); bw.Write((short)1);
        bw.Write(SR); bw.Write(SR * 2); bw.Write((short)2); bw.Write((short)16);
        Str("data"); bw.Write(data);
        foreach (var v in s) bw.Write((short)(Math.Clamp(v, -1f, 1f) * 32767));
    }

    // Only operate on a known media session. A blind play/pause keystroke can
    // start something else if the original player closes.
    GlobalSystemMediaTransportControlsSession? _pausedSession;
    bool _mediaBusy;
    long _retryAfter;

    async void MediaPause(bool lid = false)
    {
        if (_mediaBusy) return;
        _mediaBusy = true;
        try
        {
            var session = _smtc?.GetCurrentSession();
            if (session != null && session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing &&
                await session.TryPauseAsync())
            {
                _pausedSession = session;
                if (!_policy.Paused || !_autoMedia.Checked || IsDisposed)
                {
                    MediaPlay();
                    return;
                }
                if (!lid) { PlayWav(PauseWav); SaveEventSnap("pause"); }
                _mediaLog.Add(lid ? "Paused when lid closed" : "Paused while away", SideColor);
                return;
            }
        }
        catch { }
        finally { _mediaBusy = false; }
        _pausedSession = null;
        _policy.ResetPause();
        _retryAfter = Environment.TickCount64 + 5000;
        if (!IsDisposed) _mediaLog.Add("Player did not accept pause", SideColor);
    }

    async void MediaPlay(bool automatic = false)
    {
        var session = _pausedSession;
        _pausedSession = null;
        try
        {
            session ??= _smtc?.GetCurrentSession();
            if (session?.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused &&
                await session.TryPlayAsync() && !IsDisposed)
            {
                if (automatic) { PlayWav(ResumeWav); SaveEventSnap("resume"); }
                _mediaLog.Add(automatic ? "Resumed on return" : "Resumed", WatchColor);
            }
        }
        catch { }
    }
    (string text, bool playing) MediaStatus()
    {
        try
        {
            var s = _smtc?.GetCurrentSession();
            if (s == null) return ("no media", false);
            var st = s.GetPlaybackInfo().PlaybackStatus;
            if (st == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                return ("media playing", true);
            if (st == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                return ("media paused", false);
            return ("media idle", false);
        }
        catch { return ("no media", false); }
    }

    void PostMediaSample(CancellationToken token, long capturedAt, bool? present)
    {
        if (token.IsCancellationRequested) return;
        try
        {
            BeginInvoke(() =>
            {
                if (token.IsCancellationRequested || IsDisposed || !_running || !_autoMedia.Checked) return;
                UpdateMediaControl(capturedAt, present);
            });
        }
        catch (InvalidOperationException) { } // window closed while the worker was finishing
    }

    void UpdateMediaControl(long capturedAt, bool? present)
    {
        long now = Environment.TickCount64;
        if (_mediaBusy || now < _retryAfter) return;
        bool available = present.HasValue && !_camDown && now - capturedAt <= MediaPolicy.MaxSampleGapMs;
        var action = _policy.Observe(capturedAt, available, present == true, MediaStatus().playing);
        if (!_policy.Paused && action == MediaAction.None) _pausedSession = null;
        switch (action)
        {
            case MediaAction.Pause:
                MediaPause();
                break;
            case MediaAction.Resume:
                MediaPlay(automatic: true);
                break;
        }
    }
    void SaveEventSnap(string tag)
    {
        try
        {
            if (!_savePhotos) return;
            var img = _video.Image as Bitmap;
            if (img == null) return;
            string dir = AppPaths.File("snaps");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{tag}.jpg");
            using var clone = new Bitmap(img);
            clone.Save(path, System.Drawing.Imaging.ImageFormat.Jpeg);
        }
        catch { }
    }

    void ResumeIfWePaused()
    {
        if (_policy.Paused && !_mediaBusy) MediaPlay();
        _policy.ResetPause();
        try { File.Delete(LidPausedFile); } catch { }
    }
}
