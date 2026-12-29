namespace SeeMe;

internal enum MediaAction { None, Pause, Resume }

// One observation per camera sample. The UI refresh timer never advances a visit.
internal sealed class MediaPolicy
{
    const int PauseMs = 1500;
    const int ResumeMs = 4000;
    public const int MaxSampleGapMs = 1000;
    bool _seen;
    // Only one transition can be pending: absence while playing, or return while paused.
    long? _streakStart;
    long _lastSample;
    public bool Paused { get; private set; }
    public bool ConfirmingReturn => Paused && _streakStart.HasValue;

    public MediaAction Observe(long now, bool available, bool present, bool playing)
    {
        if (!available)
        {
            _streakStart = null;
            return MediaAction.None;
        }
        // Manual playback takes priority until the next visit.
        if (Paused && playing)
        {
            ResetPause();
            _seen = present;
            return MediaAction.None;
        }
        if (present) _seen = true;
        bool leaving = !Paused && playing && _seen && !present;
        bool returning = Paused && present;
        if (!leaving && !returning)
        {
            _streakStart = null;
            return MediaAction.None;
        }
        if (_streakStart == null || now < _lastSample || now - _lastSample > MaxSampleGapMs)
            _streakStart = now;
        _lastSample = now;
        if (now - _streakStart.Value < (returning ? ResumeMs : PauseMs)) return MediaAction.None;
        if (returning)
        {
            ResetPause();
            return MediaAction.Resume;
        }
        MarkPaused();
        return MediaAction.Pause;
    }

    public void MarkPaused() { Paused = true; _streakStart = null; }
    public void ResetPause() { Paused = false; _streakStart = null; }
    public void ResetCamera() { _seen = false; _streakStart = null; }
}
