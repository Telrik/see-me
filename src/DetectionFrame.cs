using OpenCvSharp;

namespace SeeMe;

// One capture loop owns the buffers. Only network outputs are cached.
// Presence timing, body hysteresis and room occupancy still run on every look.
internal sealed class DetectionFrame(Func<Mat, Detections> faces, Func<Mat, Detections> people) : IDisposable
{
    readonly Mat _source = new(), _ycrcb = new(), _luma = new(), _normalized = new();
    readonly CLAHE _clahe = Cv2.CreateCLAHE(2.0, new OpenCvSharp.Size(8, 8));
    Detections? _people;
    public Detections Faces { get; private set; }
    public bool RanInference { get; private set; }

    public void Analyze(Mat frame, bool force)
    {
        RanInference = false;
        if (!force && !_source.Empty() && _source.Size() == frame.Size() &&
            Cv2.Norm(_source, frame, NormTypes.INF) == 0) return;

        frame.CopyTo(_source);
        Cv2.CvtColor(frame, _ycrcb, ColorConversionCodes.BGR2YCrCb);
        Cv2.ExtractChannel(_ycrcb, _luma, 0);
        _clahe.Apply(_luma, _luma);
        Cv2.InsertChannel(_luma, _ycrcb, 0);
        Cv2.CvtColor(_ycrcb, _normalized, ColorConversionCodes.YCrCb2BGR);
        Faces = faces(_normalized);
        _people = null;
        RanInference = true;
    }

    public Detections People()
    {
        if (_people is { } cached) return cached;
        RanInference = true;
        var result = people(_source);
        if ((result.Boxes.Length == 0 || result.Score < PresenceDetector.BodyAcquire) &&
            Cv2.Norm(_source, _normalized, NormTypes.INF) != 0)
        {
            var alternate = people(_normalized);
            if (alternate.Score > result.Score)
                result = new(alternate.Boxes.Length > 0 ? alternate.Boxes : result.Boxes, alternate.Score);
        }
        _people = result;
        return result;
    }

    public void Dispose()
    {
        _clahe.Dispose();
        _normalized.Dispose();
        _luma.Dispose();
        _ycrcb.Dispose();
        _source.Dispose();
    }
}
