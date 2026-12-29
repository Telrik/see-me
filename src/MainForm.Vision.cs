using OpenCvSharp;

namespace SeeMe;

public sealed partial class MainForm
{
    // 3D reference head model (mm, Y-up) for the 6 landmarks used below.
    static readonly Point3f[] Model3D =
    {
        new(   0f,    0f,    0f),   // 30 nose tip
        new(   0f, -330f,  -65f),   //  8 chin
        new(-225f,  170f, -135f),   // 36 left-eye outer corner
        new( 225f,  170f, -135f),   // 45 right-eye outer corner
        new(-150f, -150f, -125f),   // 48 left mouth corner
        new( 150f, -150f, -125f),   // 54 right mouth corner
    };
    static readonly int[] LmIdx = { 30, 8, 36, 45, 48, 54 };
    static Rect Scale(Rect r, float s) =>
        new((int)(r.X * s), (int)(r.Y * s), (int)(r.Width * s), (int)(r.Height * s));

    Rect[] DetectFacesDnn(Mat bgr, int w, int h)
    {
        try
        {
            var imgRect = new Rect(0, 0, w, h);
            var inSize = _faceNative ? new OpenCvSharp.Size(w, h) : new OpenCvSharp.Size(300, 300);
            using var blob = OpenCvSharp.Dnn.CvDnn.BlobFromImage(
                bgr, 1.0, inSize, new Scalar(104, 177, 123), false, false);
            _models!.Face.SetInput(blob);
            using var prob = _models!.Face.Forward();          // shape [1,1,N,7]
            int n = prob.Size(2);
            var list = new List<Rect>();
            float maxC = 0;
            for (int i = 0; i < n; i++)
            {
                float c = prob.At<float>(0, 0, i, 2);
                if (c < 0.1f) continue;
                float x1 = prob.At<float>(0, 0, i, 3) * w, y1 = prob.At<float>(0, 0, i, 4) * h;
                float x2 = prob.At<float>(0, 0, i, 5) * w, y2 = prob.At<float>(0, 0, i, 6) * h;
                float bw = x2 - x1, bh = y2 - y1;
                // plausibility: face-sized and mostly inside the frame (see FaceMaxH)
                if (bw <= 0 || bh <= 0 || bh > h * FaceMaxH) continue;
                float cw = Math.Min(x2, w) - Math.Max(x1, 0), ch = Math.Min(y2, h) - Math.Max(y1, 0);
                if (cw < 24 || ch < 24 || cw * ch < 0.5f * bw * bh) continue;
                if (c > maxC) maxC = c;
                if (c < FaceConf) continue;   // confidence (higher = fewer false faces)
                // expand ~10% so FacemarkLBF (trained on looser boxes) fits well
                int mw = (int)(bw * 0.1), mh = (int)(bh * 0.1);
                var r = new Rect((int)x1 - mw, (int)y1 - mh, (int)bw + 2 * mw, (int)bh + 2 * mh) & imgRect;
                if (r.Width > 24 && r.Height > 24) list.Add(r);
            }
            _faceMaxConf = maxC;
            return list.ToArray();
        }
        catch when (_faceNative)
        {
            _faceNative = false;   // net can't run at this frame shape → legacy square input
            return Array.Empty<Rect>();
        }
        catch { return Array.Empty<Rect>(); }
    }

    // Letterbox the input to preserve the proportions of people near the frame edges.
    Rect[] DetectPersons(Mat bgr, int w, int h, out float maxConf, float thr = 0.15f)
    {
        maxConf = 0;
        try
        {
            var imgRect = new Rect(0, 0, w, h);
            int side = Math.Max(w, h);
            using var sq = new Mat();
            Cv2.CopyMakeBorder(bgr, sq, 0, side - h, 0, side - w, BorderTypes.Constant, new Scalar(114, 114, 114));
            // YOLOv4-tiny: scale 1/255, 416², swap R/B (Darknet expects RGB)
            using var blob = OpenCvSharp.Dnn.CvDnn.BlobFromImage(
                sq, 1 / 255.0, new OpenCvSharp.Size(416, 416), new Scalar(), true, false);
            _models!.Person.SetInput(blob);
            using var outputs = new NetOutputs(_models!.Person, _models.PersonOutputs);
            var list = new List<Rect>();
            foreach (var o in outputs.Values)
            {
                // each row: [cx, cy, w, h, objectness, class0..class79]; class 0 = person
                for (int i = 0; i < o.Rows; i++)
                {
                    float conf = o.At<float>(i, 4) * o.At<float>(i, 5);   // objectness × person score
                    if (conf > maxConf) maxConf = conf;
                    if (conf < thr) continue;
                    float cx = o.At<float>(i, 0) * side, cy = o.At<float>(i, 1) * side;
                    float bw = o.At<float>(i, 2) * side, bh = o.At<float>(i, 3) * side;
                    var r = new Rect((int)(cx - bw / 2), (int)(cy - bh / 2), (int)bw, (int)bh) & imgRect;
                    if (r.Width > 18 && r.Height > 28) list.Add(r);
                }
            }
            return list.ToArray();
        }
        catch { return Array.Empty<Rect>(); }
    }
    Gesture DetectHandGesture(Mat bgr, Mat frame, int w, int h, float scale)
    {
        _handSeen = false;
        try
        {
            using var blob = OpenCvSharp.Dnn.CvDnn.BlobFromImage(
                bgr, 1 / 255.0, new OpenCvSharp.Size(256, 256), new Scalar(), true, false);
            _models!.Hand.SetInput(blob);
            using var outputs = new NetOutputs(_models!.Hand, _models.HandOutputs);

            var boxes = new List<Rect>();
            var confs = new List<float>();
            foreach (var o in outputs.Values)
            {
                for (int i = 0; i < o.Rows; i++)
                {
                    float conf = o.At<float>(i, 4) * o.At<float>(i, 5);   // objectness × class
                    if (conf < 0.35f) continue;
                    float cx = o.At<float>(i, 0) * w, cy = o.At<float>(i, 1) * h;
                    float bw = o.At<float>(i, 2) * w, bh = o.At<float>(i, 3) * h;
                    boxes.Add(new Rect((int)(cx - bw / 2), (int)(cy - bh / 2), (int)bw, (int)bh));
                    confs.Add(conf);
                }
            }
            if (boxes.Count == 0) return Gesture.None;

            CvDnnNms(boxes, confs, out int bestIdx);
            if (bestIdx < 0) return Gesture.None;
            var box = boxes[bestIdx] & new Rect(0, 0, w, h);
            if (box.Width < 22 || box.Height < 22) return Gesture.None;
            _handSeen = true;
            Cv2.Rectangle(frame, Scale(box, scale), new Scalar(80, 220, 80), 2);   // debug: hand box
            return ClassifyHandPose(bgr, box, frame, scale);
        }
        catch { return Gesture.None; }
    }

    static void CvDnnNms(List<Rect> boxes, List<float> confs, out int best)
    {
        best = -1;
        OpenCvSharp.Dnn.CvDnn.NMSBoxes(boxes, confs, 0.35f, 0.4f, out int[] idx);
        float top = 0;
        foreach (int i in idx)
            if (confs[i] > top) { top = confs[i]; best = i; }
    }

    Gesture ClassifyHandPose(Mat bgr, Rect box, Mat frame, float scale)
    {
        try
        {
            int cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
            int side = (int)(Math.Max(box.Width, box.Height) * 1.35);   // square + margin
            var sq = new Rect(cx - side / 2, cy - side / 2, side, side) & new Rect(0, 0, bgr.Width, bgr.Height);
            if (sq.Width < 24 || sq.Height < 24) return Gesture.None;

            // This model wants NHWC [1,224,224,3] (not OpenCV's default NCHW blob).
            using var crop = new Mat(bgr, sq);
            using var rgb = new Mat();
            Cv2.CvtColor(crop, rgb, ColorConversionCodes.BGR2RGB);
            using var resized = new Mat();
            Cv2.Resize(rgb, resized, new OpenCvSharp.Size(224, 224));
            using var imgF = new Mat();
            resized.ConvertTo(imgF, MatType.CV_32FC3, 1 / 255.0);
            using var blob = imgF.Reshape(1, new[] { 1, 224, 224, 3 });   // HWC → [1,H,W,C]
            _models!.Pose.SetInput(blob);
            using var outputs = new NetOutputs(_models!.Pose, _models.PoseOutputs);

            float[]? bestLm = null; float bestMax = -1;
            foreach (var o in outputs.Values)
            {
                using var f = o.Reshape(1, 1);   // flatten to 1×N
                if (f.Cols != 63) continue;
                var arr = new float[63];
                float mx = 0;
                for (int i = 0; i < 63; i++) { arr[i] = f.At<float>(0, i); mx = Math.Max(mx, Math.Abs(arr[i])); }
                if (mx > bestMax) { bestMax = mx; bestLm = arr; }
            }
            if (bestLm == null) return Gesture.None;

            var p = new Point2f[21];
            for (int i = 0; i < 21; i++) p[i] = new Point2f(bestLm[i * 3], bestLm[i * 3 + 1]);

            bool norm = bestMax <= 2f;
            float factor = norm ? sq.Width : sq.Width / 224f;
            for (int i = 0; i < 21; i++)
            {
                int fx = (int)((sq.X + p[i].X * factor) * scale);
                int fy = (int)((sq.Y + p[i].Y * factor) * scale);
                Cv2.Circle(frame, fx, fy, 3, new Scalar(80, 255, 255), -1, LineTypes.AntiAlias);
            }

            double D(int a, int b) => Math.Sqrt(Math.Pow(p[a].X - p[b].X, 2) + Math.Pow(p[a].Y - p[b].Y, 2));
            bool idx = D(8, 0) > D(6, 0) * 1.15;     // index  tip vs pip
            bool mid = D(12, 0) > D(10, 0) * 1.15;   // middle
            bool rng = D(16, 0) > D(14, 0) * 1.15;   // ring
            bool pnk = D(20, 0) > D(18, 0) * 1.15;   // pinky
            int cnt = (idx ? 1 : 0) + (mid ? 1 : 0) + (rng ? 1 : 0) + (pnk ? 1 : 0);

            if (idx && mid && !rng && !pnk) return Gesture.Victory;
            if (cnt >= 4) return Gesture.Open;
            return Gesture.None;
        }
        catch { return Gesture.None; }
    }

    Point2f[] PoseImagePoints(Point2f[] lm)
    {
        var pts = new Point2f[LmIdx.Length];
        for (int i = 0; i < LmIdx.Length; i++) pts[i] = lm[LmIdx[i]];
        return pts;
    }

    (float yaw, float pitch, float roll, bool ok) EstimatePose(Point2f[] lm, int w, int h)
    {
        try
        {
            if (lm.Length < 68) return default;
            double f = w;
            var cam = new double[,] { { f, 0, w / 2.0 }, { 0, f, h / 2.0 }, { 0, 0, 1 } };
            var dist = new double[] { 0, 0, 0, 0 };

            double[] rvec = new double[3], tvec = new double[3];
            Cv2.SolvePnP(Model3D, PoseImagePoints(lm), cam, dist,
                ref rvec, ref tvec, false, SolvePnPFlags.Iterative);
            Cv2.Rodrigues(rvec, out double[,] R, out _);

            double sy = Math.Sqrt(R[0, 0] * R[0, 0] + R[1, 0] * R[1, 0]);
            double pitch, yaw, roll;
            if (sy > 1e-6)
            {
                pitch = Math.Atan2(R[2, 1], R[2, 2]);
                yaw = Math.Atan2(-R[2, 0], sy);
                roll = Math.Atan2(R[1, 0], R[0, 0]);
            }
            else
            {
                pitch = Math.Atan2(-R[1, 2], R[1, 1]);
                yaw = Math.Atan2(-R[2, 0], sy);
                roll = 0;
            }

            float Deg(double r) => (float)(r * 180.0 / Math.PI);
            float Fold(float a) { while (a > 90) a -= 180; while (a < -90) a += 180; return a; }
            return (Fold(Deg(yaw)), Fold(Deg(pitch)), Fold(Deg(roll)), true);
        }
        catch { return default; }
    }
    static FaceState NextState(float yaw, float pitch, FaceState prev)
    {
        float ay = Math.Abs(yaw), ap = Math.Abs(pitch);

        bool side = prev == FaceState.Side ? ay > 38 : ay > 45;
        if (side) return FaceState.Side;

        bool watching = prev == FaceState.Watching
            ? (ay <= 26 && ap <= 24)   // stay watching until clearly turned away
            : (ay <= 18 && ap <= 16);  // become watching only when fairly centered
        return watching ? FaceState.Watching : FaceState.NotWatching;
    }

    (string text, Color color) StateVisual(FaceState s, int count, float yaw, float pitch)
    {
        string who = count > 1 ? $"  (×{count})" : "";
        float dy = yaw * YawSign;
        return s switch
        {
            FaceState.Watching => ($"Watching the laptop{who}", WatchColor),
            FaceState.Side => ($"Side view — turned {(dy > 0 ? "right" : "left")}{who}", SideColor),
            FaceState.NotWatching => ($"{DirectionText(yaw, pitch)}{who}", AwayColor),
            FaceState.Present => ($"Human detected{who}", AwayColor),
            _ => ("No one in view", OffColor),
        };
    }

    // Builds "Looking left & down" style text from the smoothed angles.
    static string DirectionText(float yaw, float pitch)
    {
        float dy = yaw * YawSign, dp = pitch * PitchSign;
        string h = dy > 12 ? "right" : dy < -12 ? "left" : "";
        string v = dp > 10 ? "down" : dp < -10 ? "up" : "";
        if (h == "" && v == "") return "Looking away";
        if (h == "") return $"Looking {v}";
        if (v == "") return $"Looking {h}";
        return $"Looking {h} & {v}";
    }

    static Scalar StateColorBgr(FaceState s)
    {
        Color c = s switch
        {
            FaceState.Watching => WatchColor,
            FaceState.Side => SideColor,
            FaceState.NotWatching => AwayColor,
            FaceState.Present => AwayColor,
            _ => OffColor,
        };
        return new Scalar(c.B, c.G, c.R); // OpenCV is BGR
    }
}
