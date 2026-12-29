namespace SeeMe;

internal sealed class CaptureSchedule(int hiddenMs, int visibleMs)
{
    const int ConfirmMs = 250;
    const int ConfirmLooks = 16;
    const int MotionLooks = 4;
    int _motionLooks;

    // A change in a previously empty room gets a brief second look. Never slow
    // the configured cadence or shorten the presence timeout for these extra looks.
    public (int Period, int FreshnessPeriod, bool Confirming) Next(bool visible, int misses, bool watchMedia = false)
    {
        if (watchMedia)
        {
            int period = Math.Min(visible ? visibleMs : hiddenMs, ConfirmMs);
            return (period, period, true);
        }
        if (visible) return (visibleMs, visibleMs, false);
        int quick = Math.Min(hiddenMs, ConfirmMs);
        if (misses > 0 && misses <= ConfirmLooks) return (quick, quick, true);
        if (misses > ConfirmLooks && _motionLooks > 0) return (quick, hiddenMs, true);
        return (hiddenMs, hiddenMs, false);
    }

    public void Observe(bool visible, bool covered, int misses, bool changed)
    {
        if (visible || covered || misses <= ConfirmLooks) _motionLooks = 0;
        else if (_motionLooks > 0) _motionLooks--;
        else if (changed) _motionLooks = MotionLooks;
    }
}
