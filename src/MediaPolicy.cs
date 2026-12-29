namespace SeeMe;

internal enum MediaAction { None, Pause, Resume }

// Decisions run on the UI thread. Time and playback state are supplied by the caller.
internal sealed class MediaPolicy
{
    public const int AbsentMs = 3000;
    const int ResumeMs = 2000;
    bool _seen;
    long? _returnedAt;
    public bool Paused { get; private set; }

    public MediaAction Observe(long now, bool available, bool present, int misses, double unseenMs, bool playing)
    {
        if (!available)
        {
            _returnedAt = null;
            return MediaAction.None;
        }
        // Manual playback takes priority until the next visit.
        if (Paused && playing)
        {
            ResetPause();
            _seen = present;
            return MediaAction.None;
        }
        if (present)
        {
            _seen = true;
            if (!Paused) return MediaAction.None;
            _returnedAt ??= now;
            if (now - _returnedAt.Value < ResumeMs) return MediaAction.None;
            ResetPause();
            return MediaAction.Resume;
        }
        _returnedAt = null;
        if (!_seen || Paused || misses < 3 || unseenMs < AbsentMs || !playing) return MediaAction.None;
        MarkPaused();
        return MediaAction.Pause;
    }

    public void MarkPaused() { Paused = true; _returnedAt = null; }
    public void ResetPause() { Paused = false; _returnedAt = null; }
    public void ResetCamera() { _seen = false; _returnedAt = null; }
}
