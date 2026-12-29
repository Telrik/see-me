using OpenCvSharp;
using OpenCvSharp.Dnn;

namespace SeeMe;

internal sealed class PresenceDetector(DetectionModels models, string directory, int? device) : IDisposable
{
    const float FaceConf = 0.60f, FaceMaxH = 0.60f;
    const float Margin = 0.001f;
    public const float BodyAcquire = 0.30f, BodyMaintain = 0.15f;

    // Null keeps the original OpenCV path, -1 selects ONNX CPU, 0+ a DirectML adapter.
    public static int? SelectDevice(string? mode, string? adapter, string? legacy)
    {
        if (string.IsNullOrEmpty(mode) && !string.IsNullOrEmpty(legacy)) return null;
        return mode?.ToLowerInvariant() switch
        {
            "onnx-cpu" => -1,
            null or "" or "directml" => int.TryParse(adapter, out int index) && index >= 0 ? index : 0,
            _ => null
        };
    }

    readonly InferenceGuard _faces = new(device.HasValue);
    readonly InferenceGuard _persons = new(device.HasValue);
    FaceInference? _face;
    PersonInference? _person;
    bool _native = true;

    public static int Level(float score) => score >= BodyAcquire ? 2 : score >= BodyMaintain ? 1 : 0;
    string Backend => device == -1 ? "ONNX CPU" : $"DirectML {device}";
    internal bool FaceAccelerated => _native && _faces.Enabled && _face != null;
    internal bool PersonAccelerated => _persons.Enabled && _person != null;
    public string FaceBackend => !_native || !_faces.Enabled ? "OpenCV" : FaceAccelerated ? Backend : "pending";
    public string PersonBackend => !_persons.Enabled ? "OpenCV" : PersonAccelerated ? Backend : "pending";

    // Caffe uses BGR. OpenCvSharp's default channel swap changes face decisions.
    internal static Mat FaceInput(Mat bgr, OpenCvSharp.Size size) =>
        CvDnn.BlobFromImage(bgr, 1, size, new Scalar(104, 177, 123), swapRB: false, crop: false);

    public Detections Faces(Mat bgr)
    {
        int w = bgr.Width, h = bgr.Height;
        if (_face != null && _face.Height != h)
        {
            ReleaseFace();
            _faces.RequireCheck();
        }
        var size = _native ? bgr.Size() : new OpenCvSharp.Size(300, 300);
        using var blob = FaceInput(bgr, size);

        Detections Original()
        {
            models.Face.SetInput(blob);
            using var output = models.Face.Forward();
            return DecodeFaces(output, w, h);
        }
        Detections Accelerated()
        {
            _face ??= new FaceInference(directory, h, device!.Value);
            using var output = _face.Forward(blob);
            return DecodeFaces(output, w, h);
        }
        try
        {
            return _native && w == 640 ? _faces.Run(Accelerated, Original, ReleaseFace) : Original();
        }
        catch (OpenCVException) when (_native)
        {
            // An unsupported Caffe input shape still gets the original square fallback.
            _native = false;
            ReleaseFace();
            return Faces(bgr);
        }
    }

    static Detections DecodeFaces(Mat prob, int w, int h)
    {
        var imgRect = new Rect(0, 0, w, h);
        bool borderline = false;
        int n = prob.Size(2);
        var list = new List<Rect>();
        float maxC = 0;
        for (int i = 0; i < n; i++)
        {
            float c = prob.At<float>(0, 0, i, 2);
            if (!float.IsFinite(c)) throw new InvalidDataException("Invalid face score.");
            if (c < 0.1f) continue;
            float x1 = prob.At<float>(0, 0, i, 3) * w, y1 = prob.At<float>(0, 0, i, 4) * h;
            float x2 = prob.At<float>(0, 0, i, 5) * w, y2 = prob.At<float>(0, 0, i, 6) * h;
            float bw = x2 - x1, bh = y2 - y1;
            // plausibility: face-sized and mostly inside the frame (see FaceMaxH)
            if (bw <= 0 || bh <= 0 || bh > h * FaceMaxH) continue;
            float cw = Math.Min(x2, w) - Math.Max(x1, 0), ch = Math.Min(y2, h) - Math.Max(y1, 0);
            if (cw < 24 || ch < 24 || cw * ch < 0.5f * bw * bh) continue;
            if (c > maxC) maxC = c;
            borderline |= Math.Abs(c - FaceConf) <= Margin;
            if (c < FaceConf) continue;   // confidence (higher = fewer false faces)
            // expand ~10% so FacemarkLBF (trained on looser boxes) fits well
            int mw = (int)(bw * 0.1), mh = (int)(bh * 0.1);
            var r = new Rect((int)x1 - mw, (int)y1 - mh, (int)bw + 2 * mw, (int)bh + 2 * mh) & imgRect;
            if (r.Width > 24 && r.Height > 24) list.Add(r);
        }
        return new(list.ToArray(), maxC, borderline);
    }

    public Detections People(Mat bgr)
    {
        int w = bgr.Width, h = bgr.Height;
        int side = Math.Max(w, h);
        using var sq = new Mat();
        Cv2.CopyMakeBorder(bgr, sq, 0, side - h, 0, side - w, BorderTypes.Constant, Scalar.All(114));
        using var blob = CvDnn.BlobFromImage(sq, 1 / 255.0, new OpenCvSharp.Size(416, 416), default, swapRB: true, crop: false);

        Detections Accelerated()
        {
            _person ??= new PersonInference(directory, device!.Value);
            return _person.Forward(blob, w, h);
        }
        return _persons.Run(Accelerated, () => OriginalPeople(blob, w, h, side), ReleasePerson);
    }

    Detections OriginalPeople(Mat blob, int w, int h, int side)
    {
        float maxConf = 0;
        var imgRect = new Rect(0, 0, w, h);
        models.Person.SetInput(blob);
        using var outputs = new NetOutputs(models.Person, models.PersonOutputs);
        var list = new List<Rect>();
        foreach (var o in outputs.Values)
        {
            // each row: [cx, cy, w, h, objectness, class0..class79]; class 0 = person
            for (int i = 0; i < o.Rows; i++)
            {
                float conf = o.At<float>(i, 4) * o.At<float>(i, 5);   // objectness × person score
                if (conf > maxConf) maxConf = conf;
                if (conf < BodyMaintain) continue;
                float cx = o.At<float>(i, 0) * side, cy = o.At<float>(i, 1) * side;
                float bw = o.At<float>(i, 2) * side, bh = o.At<float>(i, 3) * side;
                var r = new Rect((int)(cx - bw / 2), (int)(cy - bh / 2), (int)bw, (int)bh) & imgRect;
                if (r.Width > 18 && r.Height > 28) list.Add(r);
            }
        }
        return new(list.ToArray(), maxConf);
    }

    void ReleaseFace() { _face?.Dispose(); _face = null; }
    void ReleasePerson() { _person?.Dispose(); _person = null; }
    public void Dispose() { ReleaseFace(); ReleasePerson(); }
}
