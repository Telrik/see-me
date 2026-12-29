using OpenCvSharp;

namespace SeeMe;

internal readonly record struct Detections(Rect[] Boxes, float Score, bool Borderline = false);

// Each detector validates independently, including after a resolution change.
// The original OpenCV result always wins on a check frame.
internal sealed class InferenceGuard(bool enabled)
{
    public const int CheckInterval = 120;
    int _remaining;
    public bool Enabled { get; private set; } = enabled;
    public void RequireCheck() => _remaining = 0;

    public Detections Run(Func<Detections> accelerated, Func<Detections> original, Action disable)
    {
        if (!Enabled) return original();
        Detections result;
        try
        {
            result = accelerated();
            if (!float.IsFinite(result.Score) || result.Score is < 0 or > 1)
                throw new InvalidDataException("Invalid confidence.");
        }
        catch (Exception)
        {
            Enabled = false;
            disable();
            return original();
        }

        if (_remaining-- > 0 && !result.Borderline) return result;
        var reference = original();
        if (Math.Abs(reference.Score - result.Score) > 0.001f ||
            !SameBoxes(reference.Boxes, result.Boxes) ||
            PresenceDetector.Level(reference.Score) != PresenceDetector.Level(result.Score))
        {
            Enabled = false;
            disable();
        }
        _remaining = CheckInterval - 1;
        return reference;
    }

    static bool SameBoxes(Rect[] expected, Rect[] actual)
    {
        if (expected.Length != actual.Length) return false;
        for (int i = 0; i < expected.Length; i++)
        {
            var a = expected[i];
            var b = actual[i];
            if (Math.Abs(a.X - b.X) > 1 || Math.Abs(a.Y - b.Y) > 1 ||
                Math.Abs(a.Width - b.Width) > 1 || Math.Abs(a.Height - b.Height) > 1) return false;
        }
        return true;
    }
}
