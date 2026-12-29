using OpenCvSharp;

namespace SeeMe;

public sealed partial class MainForm
{
    // ⚡ lightning bolts shooting from the eyes, aimed where the head looks ⚡
    void DrawEyeLightning(Mat frame, Point2f[] lm, float scale, float yaw, float pitch)
    {
        try
        {
            if (lm.Length < 68) return;
            var eyeL = EyeCenter(lm, 36, 41, scale);   // image-left eye
            var eyeR = EyeCenter(lm, 42, 47, scale);   // image-right eye
            double eyeDist = Math.Sqrt(Math.Pow(eyeR.X - eyeL.X, 2) + Math.Pow(eyeR.Y - eyeL.Y, 2));
            double boltLen = Math.Max(120, eyeDist * 3.4);

            // direction from head pose: yaw → horizontal, pitch → vertical
            double dx = Math.Sin(yaw * YawSign * Math.PI / 180.0);
            double dy = Math.Sin(pitch * PitchSign * Math.PI / 180.0);
            double mag = Math.Sqrt(dx * dx + dy * dy);

            if (mag > 0.20)
            {
                dx /= mag; dy /= mag;                  // aimed beams when turned
                DrawLightning(frame, eyeL.X, eyeL.Y, dx, dy, boltLen);
                DrawLightning(frame, eyeR.X, eyeR.Y, dx, dy, boltLen);
            }
            else
            {
                // facing forward → beams fan outward to the sides
                DrawLightning(frame, eyeL.X, eyeL.Y, -0.94, -0.34, boltLen);
                DrawLightning(frame, eyeR.X, eyeR.Y, 0.94, -0.34, boltLen);
            }
        }
        catch { }
    }

    static PointF EyeCenter(Point2f[] lm, int a, int b, float scale)
    {
        float x = 0, y = 0;
        for (int i = a; i <= b; i++) { x += lm[i].X; y += lm[i].Y; }
        int n = b - a + 1;
        return new PointF(x / n * scale, y / n * scale);
    }

    void DrawLightning(Mat f, double sx, double sy, double dx, double dy, double length)
    {
        const int seg = 9;
        double step = length / seg;
        double px = -dy, py = dx;            // perpendicular for jagged offset
        var pts = new List<OpenCvSharp.Point> { new((int)sx, (int)sy) };
        for (int i = 1; i <= seg; i++)
        {
            double bx = sx + dx * step * i, by = sy + dy * step * i;
            double taper = Math.Sin(Math.PI * i / seg);      // 0 at ends, peak in middle
            double off = (_rng.NextDouble() * 2 - 1) * 18 * taper;
            pts.Add(new OpenCvSharp.Point((int)(bx + px * off), (int)(by + py * off)));
        }

        var glow = new Scalar(255, 170, 70);     // electric blue (BGR)
        var core = new Scalar(255, 255, 255);    // white-hot core
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Cv2.Line(f, pts[i], pts[i + 1], glow, 7, LineTypes.AntiAlias);
            Cv2.Line(f, pts[i], pts[i + 1], core, 2, LineTypes.AntiAlias);
        }

        // a forked branch partway along
        int bi = 3 + _rng.Next(3);
        if (bi + 1 < pts.Count)
        {
            double ang = Math.Atan2(dy, dx) + (_rng.NextDouble() * 1.3 - 0.65);
            double bl = length * 0.45;
            var ep = new OpenCvSharp.Point(
                (int)(pts[bi].X + Math.Cos(ang) * bl),
                (int)(pts[bi].Y + Math.Sin(ang) * bl));
            Cv2.Line(f, pts[bi], ep, glow, 4, LineTypes.AntiAlias);
            Cv2.Line(f, pts[bi], ep, core, 1, LineTypes.AntiAlias);
        }

        // glowing spark at the eye
        Cv2.Circle(f, (int)sx, (int)sy, 5, glow, -1, LineTypes.AntiAlias);
        Cv2.Circle(f, (int)sx, (int)sy, 2, core, -1, LineTypes.AntiAlias);
    }

    static double Dist(Point2f a, Point2f b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    // mouth-aspect-ratio: vertical inner-lip opening ÷ mouth width (0 closed, ~0.6+ wide open)
    static double MouthAspectRatio(Point2f[] lm)
    {
        if (lm.Length < 68) return 0;
        double w = Dist(lm[48], lm[54]);   // mouth corners (outer — reliably placed)
        if (w < 1) return 0;
        // outer top lip (50,51,52) ↔ outer bottom lip (58,57,56)
        double v = (Dist(lm[50], lm[58]) + Dist(lm[51], lm[57]) + Dist(lm[52], lm[56])) / 3.0;
        return v / w;
    }

    // 🔥 erupt fire/lava from the mouth when it's open 🔥
    void DrawMouthFire(Mat frame, Point2f[] lm, float scale, float yaw, float pitch)
    {
        try
        {
            if (lm.Length < 68) return;
            if (MouthAspectRatio(lm) < MouthOpenExit) return;   // mouth closed → no fire
            double w = Dist(lm[60], lm[64]);

            float cx = 0, cy = 0;
            for (int i = 60; i < 68; i++) { cx += lm[i].X; cy += lm[i].Y; }
            double mx = cx / 8f * scale, my = cy / 8f * scale;
            double mouthW = w * scale;

            // aim with the head, plus a downward billow
            double dx = Math.Sin(yaw * YawSign * Math.PI / 180.0);
            double dy = Math.Sin(pitch * PitchSign * Math.PI / 180.0) + 0.6;
            double mag = Math.Sqrt(dx * dx + dy * dy);
            if (mag < 0.01) { dx = 0; dy = 1; mag = 1; }
            dx /= mag; dy /= mag;

            double length = Math.Max(150, mouthW * 4.5);
            DrawFireBreath(frame, mx, my, dx, dy, length, mouthW);
        }
        catch { }
    }

    void DrawFireBreath(Mat f, double mx, double my, double dx, double dy, double length, double mouthW)
    {
        double px = -dy, py = dx;   // perpendicular = cone spread axis

        void Puffs(int n, double minFrac, double range, double baseR, double rGrow, Scalar col)
        {
            for (int i = 0; i < n; i++)
            {
                double frac = minFrac + _rng.NextDouble() * range;
                double dist = frac * length;
                double spread = (_rng.NextDouble() * 2 - 1) * (0.15 + frac) * mouthW;
                int x = (int)(mx + dx * dist + px * spread);
                int y = (int)(my + dy * dist + py * spread);
                int r = (int)(baseR + frac * mouthW * rGrow + _rng.NextDouble() * 5);
                Cv2.Circle(f, x, y, Math.Max(2, r), col, -1, LineTypes.AntiAlias);
            }
        }

        // layered so bright sits on top: dark-red glow → orange → yellow-white core
        Puffs(14, 0.25, 0.75, mouthW * 0.35, 0.55, new Scalar(20, 30, 180));   // dark red (BGR)
        Puffs(14, 0.08, 0.60, mouthW * 0.25, 0.40, new Scalar(20, 140, 255));  // orange
        Puffs(10, 0.00, 0.32, mouthW * 0.14, 0.20, new Scalar(150, 240, 255)); // hot yellow
    }
}
