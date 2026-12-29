using OpenCvSharp;

namespace SeeMe;

internal sealed class PersonInference(string directory, int device) : IDisposable
{
    readonly InferenceGraph _graph = new(directory, "person", 416, 416, device);

    // YOLOv4-tiny's two output grids. Match the masks and scale_x_y in the
    // pinned config and the score calculation used by the OpenCV Region layer.
    static readonly (int Width, int Height)[] Anchors = [(81,82), (135,169), (344,319), (23,27), (37,58), (81,82)];
    static float Logistic(float value) => 1f / (1f + MathF.Exp(-value));

    public Detections Forward(Mat blob, int width, int height)
    {
        using var results = _graph.Run(blob);
        if (results.Count != 2) throw new InvalidDataException("Unexpected YOLO outputs.");
        var boxes = new List<Rect>();
        int side = Math.Max(width, height);
        var bounds = new Rect(0, 0, width, height);
        float maximum = 0;
        bool borderline = false;
        int layer = 0;
        foreach (var output in results)
        {
            var map = output.GetTensorDataAsSpan<float>();
            int grid = layer == 0 ? 13 : 26, cells = grid * grid;
            if (map.Length != 18 * cells) throw new InvalidDataException("Unexpected YOLO grid.");
            for (int i = 0; i < cells; ++i)
            for (int a = 0; a < 3; ++a)
            {
                int p = 6 * a * cells + i;
                float obj = Logistic(map[p + 4 * cells]);
                float prob = obj * Logistic(map[p + 5 * cells]);
                if (!float.IsFinite(prob)) throw new InvalidDataException("Invalid YOLO score.");
                // OpenCV's Region layer clips before the second objectness product.
                borderline |= Math.Abs(prob - 0.2f) <= 0.001f;
                if (prob <= 0.2f) continue;
                float conf = obj * prob;
                maximum = Math.Max(conf, maximum);
                borderline |= Math.Abs(conf - PresenceDetector.BodyMaintain) <= 0.001f;
                if (conf < PresenceDetector.BodyMaintain) continue;
                float dx = (Logistic(map[p]) - 0.5f) * 1.05f + 0.5f;
                float dy = (Logistic(map[p + cells]) - 0.5f) * 1.05f + 0.5f;
                float x = (i % grid + dx) / grid * side, y = (i / grid + dy) / grid * side;
                var anchor = Anchors[layer * 3 + a];
                float w = MathF.Exp(map[p + 2 * cells]) * anchor.Width / 416 * side;
                float h = MathF.Exp(map[p + 3 * cells]) * anchor.Height / 416 * side;
                float left = x - w / 2, top = y - h / 2;
                // Tiny rounding changes at a pixel boundary can alter a displayed box.
                static bool NearPixel(float v) => Math.Abs(v - MathF.Round(v)) < 0.002f;
                borderline |= NearPixel(left) || NearPixel(top) || NearPixel(w) || NearPixel(h);
                var box = new Rect((int)left, (int)top, (int)w, (int)h) & bounds;
                if (box.Width > 18 && box.Height > 28) boxes.Add(box);
            }
            ++layer;
        }
        borderline |= Math.Abs(maximum - PresenceDetector.BodyAcquire) <= 0.001f;
        return new(boxes.ToArray(), maximum, borderline);
    }

    public void Dispose() => _graph.Dispose();
}
