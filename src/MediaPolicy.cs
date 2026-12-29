namespace SeeMe;

internal enum MediaAction { None, Pause, Resume }

// One observation per camera sample. The UI refresh timer never advances a visit.
internal sealed class MediaPolicy
{
    const int ResumeMs = 4000;
    public const int MaxSampleGapMs = 1000;
    bool _seen;
    long? _returnedAt;
    long _lastReturnSample;
    public bool Paused { get; private set; }
    public bool ConfirmingReturn => _returnedAt.HasValue;

    public MediaAction Observe(long now, bool available, bool present, bool playing)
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
            if (_returnedAt == null || now - _lastReturnSample > MaxSampleGapMs || now < _lastReturnSample)
                _returnedAt = now;
            _lastReturnSample = now;
            if (now - _returnedAt.Value < ResumeMs) return MediaAction.None;
            ResetPause();
            return MediaAction.Resume;
        }
        _returnedAt = null;
        if (!_seen || Paused || !playing) return MediaAction.None;
        MarkPaused();
        return MediaAction.Pause;
    }

    public void MarkPaused() { Paused = true; _returnedAt = null; }
    public void ResetPause() { Paused = false; _returnedAt = null; }
    public void ResetCamera() { _seen = false; _returnedAt = null; }
}
