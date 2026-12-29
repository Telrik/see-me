using System.Diagnostics;
using OpenCvSharp;
using OpenCvSharp.Extensions;

namespace SeeMe;

public sealed partial class MainForm
{

    volatile int _absentLooks;        // consecutive looks with nobody in them (0 = you're here)

    const int VisibleMs = 1000;       // 1 fps with the window on screen
    const int HiddenMs = 1000;        // 1 fps in the tray
    volatile bool _uiVisible;         // window actually on screen (set by the UI timer)
    volatile bool _watchMedia;        // playing or confirming a return
    volatile int _periodMs = HiddenMs;
    static int FramePeriod(string key, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(key), out int ms) ? Math.Clamp(ms, 50, 5000) : fallback;
    readonly int _hiddenMs = FramePeriod("SEE_ME_HIDDEN_MS", HiddenMs);
    readonly int _visibleMs = FramePeriod("SEE_ME_VISIBLE_MS", VisibleMs);
    int BodyFreshMs => _periodMs * 2 + 350;

    const double OccupiedFrac = 0.12;
    const double RelearnStillMs = 5000;
    const double StillMotionFrac = 0.015;   // measured empty-room noise peaks ≈ 0.011
    const double CoverDetail = 4.5, UncoverDetail = 5.5;
    const double OccShortBridgeMs = 2000;   // bridge short detector dropouts regardless of the view
    const double SnapSameFrac = 0.15;       // view ≈ last-seen snapshot (measured: present 0.00, left ≥0.20)
    const double OccBridgeMaxMs = 60000;    // occupancy may hold presence ≤ 60 s past last detection
    // "nothing in the picture changed" gate for the detectors (tray mode)
    const int NetMaxIdleMs = 5000;          // never go longer than this without a real look
    const double NetSameFrac = 0.03;        // changed-pixel share; empty-room sensor noise ≈ 0.01

    int _lastLogArgb = -1;            // last logged state colour (for change detection)
    DateTime _lastStateLog = DateTime.MinValue;   // rate-limit state logging
    readonly Random _rng = new();     // jitter for the eye-lightning effect

    // ---- capture / detection ----
    volatile bool _camDown;           // camera running but its stream died; it is being reopened
    volatile bool _lensCovered;       // the picture has no edges at all: something is over the lens

    // ---- shared state (worker -> ui) ----
    volatile string _stateText = "Starting…";
    volatile int _stateArgb = unchecked((int)0xFF5A5A69);
    volatile int _faceCount;
    volatile bool _haveAngles;
    volatile bool _mouthOpen;
    volatile int _gesture;            // current hand gesture (0 none,1 fist,2 V,3 open)
    volatile bool _handSeen;          // YOLO found a hand this frame
    DateTime _lastBody = DateTime.MinValue;   // includes occupancy for the dashboard only
    DateTime _lastYolo = DateTime.MinValue;   // last YOLO-only body hit (used to judge "scene empty")
    volatile bool _occupied;          // background-difference occupancy this frame
    volatile float _yaw, _pitch, _roll, _fps;
    DateTime _lastFace = DateTime.MinValue;
    DateTime _lastRealFace = DateTime.MinValue;   // last *actual* detection (not hold-bridged)
    bool _mouthWasOpen;               // for logging open/close transitions
    int _lastGestureLogged = -1;      // for logging gesture changes

    enum Gesture { None = 0, Fist = 1, Victory = 2, Open = 3 }

    const double MouthOpenEnter = 0.95;   // only a wide-open mouth counts
    const double MouthOpenExit = 0.72;

    long _learnEmptyDeadline;
    volatile bool _running;
    CancellationTokenSource? _cts;
    Task _cleanup = Task.CompletedTask;
    Task? _worker;
    int _framePending;

    void RequestLearnEmpty()
    {
        if (!_running) return;
        System.Threading.Interlocked.Exchange(ref _learnEmptyDeadline, DateTime.UtcNow.AddSeconds(8).Ticks);
        _log.Add("Learning empty room in 8 s — step out of view now", Accent);
    }

    static string BgRefPath => AppPaths.File("empty_ref.png");
    static bool SaveBgRef(Mat bgRef)
    {
        try { return Cv2.ImWrite(BgRefPath, bgRef); }
        catch { return false; }
    }
    static bool LoadBgRef(Mat into)
    {
        try
        {
            if (!File.Exists(BgRefPath)) return false;
            using var img = Cv2.ImRead(BgRefPath, ImreadModes.Grayscale);
            if (img.Empty()) return false;
            img.CopyTo(into);
            return true;
        }
        catch { return false; }
    }

    enum FaceState { None, Watching, NotWatching, Side, Present }

    void CaptureLoop(MjpgCamera? mjpg, VideoCapture? capture, CancellationToken token)
    {
        using var frame = new Mat();
        using var small = new Mat();
        using var gray = new Mat();
        using var models = DetectionModels.Load(AppPaths.Data);
        var detector = models.Presence;
        using var detection = new DetectionFrame(detector.Faces, detector.People);
        var schedule = new CaptureSchedule(_hiddenMs, _visibleMs);
        bool previousFull = false;
        string? lastBackend = null;
        float faceMax = 0;
        using var clahe = Cv2.CreateCLAHE(2.0, new OpenCvSharp.Size(8, 8));
        // background-difference occupancy buffers ("is the chair occupied vs empty")
        using var occGray = new Mat();
        using var occBlur = new Mat();
        using var bgRef = new Mat();
        using var occDiff = new Mat();
        using var oldBlur = new Mat();        // frame from ~1.5 s ago (slow-motion / stillness check)
        using var occSnap = new Mat();        // how the view looked the last time you were detected
        bool refTrusted = LoadBgRef(bgRef);   // reuse a previously-learned empty scene
        bool haveOld = false, haveSnap = false;
        DateTime oldAt = DateTime.MinValue, stillSince = DateTime.UtcNow;
        double lastSlowMotion = 1;
        float lastBodyMax = 0;
        var loopStart = DateTime.UtcNow;      // camera warm-up guard (exposure settles, junk detections)
        var sw = Stopwatch.StartNew();
        int frames = 0;

        // --- persistent tracking / smoothing state (survives across frames) ---
        FaceState state = FaceState.None;
        bool haveSmooth = false;
        float sYaw = 0, sPitch = 0, sRoll = 0;
        Rect holdBox = default;
        int missed = 0;                   // dropout bridging (nose scratch, hand near face, glance down)
        const float Ema = 0.55f;          // angle smoothing factor (higher = smoother)
        int gFrame = 0; Gesture gesture = Gesture.None;   // hand-gesture state
        int pFrame = 0; Rect[] persons = Array.Empty<Rect>();   // person-detection state (cached between runs)

        using var dbg = OpenDiagnostics();
        string occupancy = "-";
        long lastShot = 0;
        int curThreads = 0;    // OpenCV worker threads currently set (0 = not yet)
        using var netBlur = new Mat();   // the view the last time the nets actually ran
        using var tiny = new Mat();      // 80×45 grey + its Laplacian: the covered-lens test
        using var tinyLap = new Mat();
        bool covered = false, readFailed = false;
        bool haveNetBlur = false, lastHadBody = false;
        long lastNetRun = 0;
        Rect[] lastFaces = Array.Empty<Rect>();

        while (!token.IsCancellationRequested && _running)
        {
            bool full = _uiVisible;
            models.ReleaseIdle(full, Environment.TickCount64);
            var (period, freshnessPeriod, confirming) = schedule.Next(full, _absentLooks, _watchMedia);
            _periodMs = freshnessPeriod;
            bool slow = period >= 500;    // a look a second: every detector can run on every look

            int wantThreads = confirming || !slow ? 4 : 1;
            if (wantThreads != curThreads)
            {
                Cv2.SetNumThreads(wantThreads);
                curThreads = wantThreads;
            }

            long wait = period - (Environment.TickCount64 - lastShot);
            if (wait > 0)
            {
                token.WaitHandle.WaitOne((int)Math.Min(wait, 100));
                continue;
            }

            long t0 = Environment.TickCount64;
            bool got = mjpg != null
                ? mjpg.Read(frame, 1000, half: !full)
                : capture!.Grab() && capture.Retrieve(frame) && !frame.Empty();
            if (!got)
            {
                if (!readFailed) PostMediaSample(token, Environment.TickCount64, null);
                readFailed = true;
                // MjpgCamera reopens a dead stream by itself; just say so, once
                if (mjpg != null && !_camDown && mjpg.Down)
                {
                    _camDown = true;
                    int err = mjpg.LastError;
                    try { BeginInvoke(() => _log.Add("Camera stopped sending pictures" + (err != 0 ? $" (0x{err:X8})" : "") + " — reconnecting", AwayColor)); } catch { }
                }
                Thread.Sleep(15);
                continue;
            }
            readFailed = false;
            if (_camDown)
            {
                _camDown = false;
                try { BeginInvoke(() => _log.Add("Camera back", WatchColor)); } catch { }
            }
            lastShot = Environment.TickCount64;

            int w = frame.Width, h = frame.Height;
            const int detW = 640;
            float scale = w / (float)detW;
            int detH = (int)(h / scale);
            int holdFrames = Math.Max(2, 1200 / period);   // bridge ≈1.2 s of dropouts

            if (refTrusted && (bgRef.Width != detW || bgRef.Height != detH)) refTrusted = false;
            if (!oldBlur.Empty() && oldBlur.Height != detH)
            {
                haveOld = haveSnap = haveNetBlur = false;
                lastFaces = persons = [];
                lastHadBody = false;
            }
            Cv2.Resize(frame, small, new OpenCvSharp.Size(detW, detH));
            Cv2.CvtColor(small, occGray, ColorConversionCodes.BGR2GRAY);
            if (full) clahe.Apply(occGray, gray);
            Cv2.GaussianBlur(occGray, occBlur, new OpenCvSharp.Size(21, 21), 0);

            Cv2.Resize(occGray, tiny, new OpenCvSharp.Size(80, 45), 0, 0, InterpolationFlags.Area);
            Cv2.Laplacian(tiny, tinyLap, MatType.CV_32F);
            Cv2.Absdiff(tinyLap, Scalar.All(0), tinyLap);
            double lensDetail = Cv2.Mean(tinyLap).Val0;
            bool wasCovered = covered;
            covered = lensDetail < (covered ? UncoverDetail : CoverDetail);
            _lensCovered = covered;
            if (covered != wasCovered)
                try { BeginInvoke(() => _log.Add(covered ? "Camera covered — can't see anyone" : "Camera uncovered", covered ? OffColor : WatchColor)); } catch { }
            if (covered)
            {
                lastFaces = Array.Empty<Rect>(); lastHadBody = false; haveNetBlur = false;
                persons = Array.Empty<Rect>();
            }

            double Frac(Mat a, Mat b, int thr)
            {
                Cv2.Absdiff(a, b, occDiff);
                Cv2.Threshold(occDiff, occDiff, thr, 255, ThresholdTypes.Binary);
                return Cv2.CountNonZero(occDiff) / (double)(occDiff.Rows * occDiff.Cols);
            }

            bool changed = !covered && !full && !confirming && haveNetBlur &&
                Frac(occBlur, netBlur, 26) > NetSameFrac;
            bool force = !haveNetBlur || full != previousFull || Environment.TickCount64 - lastNetRun >= NetMaxIdleMs;
            previousFull = full;
            bool runNets = !covered && (force || full || confirming || changed);

            Rect[] faces = lastFaces;
            if (runNets)
            {
                detection.Analyze(small, force);
                faces = detection.Faces.Boxes;
                faceMax = detection.Faces.Score;

                bool bodyHit = false;
                // Always check the body before reporting an empty frame, even
                // when the dashboard would otherwise skip drawing body boxes.
                if (faces.Length == 0 || (full && pFrame++ % (slow ? 1 : 3) == 0))
                {
                    var body = detection.People();
                    persons = body.Boxes;
                    lastBodyMax = body.Score;
                    bool recent = (DateTime.UtcNow - _lastYolo).TotalMilliseconds < 2500;
                    bool bodyNow = PresenceDetector.Level(body.Score) >= (recent ? 1 : 2);
                    if (bodyNow) { _lastYolo = _lastBody = DateTime.UtcNow; bodyHit = true; }
                    else persons = Array.Empty<Rect>();
                }
                else if (!full) persons = Array.Empty<Rect>();

                if (detection.RanInference)
                {
                    occBlur.CopyTo(netBlur); haveNetBlur = true;
                    lastNetRun = Environment.TickCount64;
                    string backend = $"Face · {detector.FaceBackend}   Body · {detector.PersonBackend}";
                    if (backend != lastBackend)
                    {
                        lastBackend = backend;
                        try { BeginInvoke(() => _log.Add(backend, Accent)); } catch (InvalidOperationException) { }
                    }
                }
                lastFaces = faces; lastHadBody = bodyHit;
            }
            else if (lastHadBody) _lastYolo = _lastBody = DateTime.UtcNow;   // same picture, same body
            // UI holds, the room reference and skipped inferences are not
            // fresh evidence of a person. Report before doing visual effects.
            bool detected = faces.Length > 0 || lastHadBody;
            if (runNets || covered) PostMediaSample(token, lastShot, detected);
            if (full)
                foreach (var pb in persons)   // faint cyan body box (visual)
                    Cv2.Rectangle(frame, Scale(pb, scale), new Scalar(200, 180, 60), 1);

            if (covered) _occupied = false;
            else
            {
                var now = DateTime.UtcNow;

                // manual "Learn empty" (8 s countdown) — still available as an override
                long dl = System.Threading.Interlocked.Read(ref _learnEmptyDeadline);
                if (dl != 0 && now.Ticks >= dl)
                {
                    occBlur.CopyTo(bgRef); refTrusted = true;
                    System.Threading.Interlocked.Exchange(ref _learnEmptyDeadline, 0);
                    bool saved = SaveBgRef(bgRef);
                    try { BeginInvoke(() => _log.Add(saved ? "Empty room learned" : "Room learned for this session only",
                        saved ? WatchColor : SideColor)); } catch (InvalidOperationException) { }
                }

                if (!haveOld || (now - oldAt).TotalMilliseconds >= 1500)
                {
                    if (haveOld) lastSlowMotion = Frac(occBlur, oldBlur, 10);
                    occBlur.CopyTo(oldBlur); oldAt = now; haveOld = true;
                    if (lastSlowMotion > StillMotionFrac) stillSince = now;
                }

                var lastDet = _lastRealFace > _lastYolo ? _lastRealFace : _lastYolo;
                double noDetMs = lastDet == DateTime.MinValue ? 1e9 : (now - lastDet).TotalMilliseconds;
                if (noDetMs < _periodMs + 400 && (now - loopStart).TotalMilliseconds > 3000)
                { occBlur.CopyTo(occSnap); haveSnap = true; }

                double frac = refTrusted ? Frac(occBlur, bgRef, 26) : 0;
                double dSnap = haveSnap ? Frac(occBlur, occSnap, 26) : 1;
                double stillMs = (now - stillSince).TotalMilliseconds;

                if ((noDetMs > RelearnStillMs && stillMs > RelearnStillMs && dSnap > 0.10) ||
                    (noDetMs > OccBridgeMaxMs && stillMs > RelearnStillMs))
                {
                    occBlur.CopyTo(bgRef); refTrusted = true;
                    frac = 0;
                }

                bool looksLikeLastSeen = haveSnap && dSnap < SnapSameFrac;
                _occupied = refTrusted && frac > OccupiedFrac &&
                    (noDetMs < OccShortBridgeMs || (looksLikeLastSeen && noDetMs < OccBridgeMaxMs));
                if (_occupied) _lastBody = now;
                if (dbg != null) occupancy = $"occ={frac:0.00} snap={dSnap:0.00} mot={lastSlowMotion:0.000} still={stillMs / 1000:0}s nodet={Math.Min(noDetMs / 1000, 999):0}s {(_occupied ? "OCC" : "empty")}";
            }

            if (faces.Length > 0 || lastHadBody || _occupied) _absentLooks = 0;
            else if (_absentLooks < 10000) _absentLooks++;
            schedule.Observe(full, covered, _absentLooks, changed);

            // hand-gesture detection — a UI readout only, so skip it entirely in the tray
            if (!full || covered) { gesture = Gesture.None; _handSeen = false; }
            else if (gFrame++ % (slow ? 1 : 3) == 0) gesture = DetectHandGesture(models, small, frame, detW, detH, scale);
            _gesture = (int)gesture;

            string text; Color color; bool haveAngles = false;
            float yaw = 0, pitch = 0, roll = 0;
            int count = faces.Length;

            if (count > 0)
            {
                int best = 0; int bestArea = 0;
                for (int i = 0; i < faces.Length; i++)
                {
                    int a = faces[i].Width * faces[i].Height;
                    if (a > bestArea) { bestArea = a; best = i; }
                }

                if (full)
                {
                    using var facesMat = new Mat(faces.Length, 1, MatType.CV_32SC4);
                    for (int i = 0; i < faces.Length; i++)
                        facesMat.Set(i, 0, new Vec4i(faces[i].X, faces[i].Y, faces[i].Width, faces[i].Height));

                    bool fitted = models.Facemark.Fit(gray, facesMat, out Point2f[][] landmarks);

                    for (int i = 0; i < faces.Length; i++)
                    {
                        bool isBest = i == best;
                        Point2f[]? lm = (fitted && i < landmarks.Length) ? landmarks[i] : null;
                        var p = lm != null ? EstimatePose(lm, detW, detH) : default;

                        if (isBest && p.ok)
                        {
                            // exponential smoothing of the angles
                            if (!haveSmooth) { sYaw = p.yaw; sPitch = p.pitch; sRoll = p.roll; haveSmooth = true; }
                            else
                            {
                                sYaw = Ema * sYaw + (1 - Ema) * p.yaw;
                                sPitch = Ema * sPitch + (1 - Ema) * p.pitch;
                                sRoll = Ema * sRoll + (1 - Ema) * p.roll;
                            }
                            haveAngles = true; yaw = sYaw; pitch = sPitch; roll = sRoll;
                        }

                        if (isBest)
                        {
                            double mar = lm != null ? MouthAspectRatio(lm) : 0;
                            _mouthOpen = lm != null && (_mouthOpen ? mar > MouthOpenExit : mar > MouthOpenEnter);
                        }

                        Scalar bc = (isBest && haveAngles) ? StateColorBgr(state) : new Scalar(150, 150, 160);
                        Cv2.Rectangle(frame, Scale(faces[i], scale), bc, 2);
                        if (lm != null)
                        {
                            foreach (var pt in lm)
                                Cv2.Circle(frame, (int)(pt.X * scale), (int)(pt.Y * scale), 1,
                                    new Scalar(80, 220, 255), -1);
                            if (p.ok) DrawEyeLightning(frame, lm, scale, p.yaw, p.pitch);
                            // fire only when the MOUTH state is on, so they always agree
                            if (isBest && _mouthOpen)
                                DrawMouthFire(frame, lm, scale, p.ok ? p.yaw : 0, p.ok ? p.pitch : 0);
                        }
                    }
                }

                holdBox = Scale(faces[best], scale);
                missed = 0;

                if (haveAngles)
                {
                    state = NextState(yaw, pitch, state);
                    (text, color) = StateVisual(state, count, yaw, pitch);
                }
                else
                {
                    state = FaceState.Present;
                    (text, color) = ($"Human detected{(count > 1 ? $"  (×{count})" : "")}", AwayColor);
                }
            }
            else if (!covered && missed < holdFrames && state != FaceState.None)
            {
                // brief detection dropout — hold the last result instead of flickering
                missed++;
                count = 1;
                if (full) Cv2.Rectangle(frame, holdBox, StateColorBgr(state), 1);
                (text, color) = state == FaceState.Watching || state == FaceState.NotWatching || state == FaceState.Side
                    ? StateVisual(state, 1, sYaw, sPitch)
                    : ($"Human detected", AwayColor);
                haveAngles = haveSmooth;
                yaw = sYaw; pitch = sPitch; roll = sRoll;
            }
            else
            {
                // frontal DNN found nothing — you might just be turned to the side.
                haveSmooth = false;
                _mouthOpen = false;
                Rect side = default; bool sideFound = false;

                if (full && !covered)
                {
                    var minFace = new OpenCvSharp.Size(detW / 10, detH / 10);
                    Rect[] pr = models.Profile.DetectMultiScale(gray, 1.1, 7, HaarDetectionTypes.ScaleImage, minFace);
                    if (pr.Length > 0) { side = pr[0]; sideFound = true; }
                    else
                    {
                        using var gf = new Mat();
                        Cv2.Flip(gray, gf, FlipMode.Y);
                        Rect[] pl = models.Profile.DetectMultiScale(gf, 1.1, 7, HaarDetectionTypes.ScaleImage, minFace);
                        if (pl.Length > 0)
                        {
                            var r0 = pl[0];
                            side = new Rect(detW - r0.X - r0.Width, r0.Y, r0.Width, r0.Height);
                            sideFound = true;
                        }
                    }
                }

                if (sideFound)
                {
                    count = 1; state = FaceState.Side;
                    holdBox = Scale(side, scale); missed = 0;   // let the hold bridge brief gaps
                    Cv2.Rectangle(frame, holdBox, new Scalar(22, 115, 249), 2);
                    (text, color) = ("Side view", SideColor);
                }
                else if ((DateTime.UtcNow - _lastBody).TotalMilliseconds < Math.Max(1500, BodyFreshMs))
                {
                    count = 1; state = FaceState.Present;
                    (text, color) = ("Present — in frame", AwayColor);
                }
                else if (gesture != Gesture.None || _handSeen)
                {
                    count = 1; state = FaceState.Present;
                    (text, color) = ("Present (face hidden)", AwayColor);
                }
                else
                {
                    state = FaceState.None;
                    (text, color) = ("No one in view", OffColor);
                }
            }

            _faceCount = count;
            if (count > 0)
            {
                _lastFace = DateTime.UtcNow;
                if (missed == 0 && faces.Length > 0) _lastRealFace = DateTime.UtcNow;
                _haveAngles = haveAngles;
                if (haveAngles) { _yaw = yaw; _pitch = pitch; _roll = roll; }
                SetState(text, color);
            }

            if (dbg != null)
                try
                {
                    dbg.WriteLine($"{DateTime.Now:HH:mm:ss.fff},{faceMax:0.00},{faces.Length},{lastBodyMax:0.00},{(runNets && detection.RanInference ? 1 : 0)},{occupancy},{(detected ? 1 : 0)},{text},{Environment.TickCount64 - t0},{_absentLooks},{period},{lensDetail:0.00}");
                }
                catch { }

            frames++;
            if (sw.ElapsedMilliseconds >= 2000)   // long window: at 1 fps a 500 ms one reads 0
            {
                _fps = frames * 1000f / sw.ElapsedMilliseconds;
                frames = 0; sw.Restart();
            }

            if ((full || _savePhotos) && !token.IsCancellationRequested &&
                Interlocked.Exchange(ref _framePending, 1) == 0)
            {
                Bitmap? pending = null;
                try
                {
                    pending = BitmapConverter.ToBitmap(frame);
                    BeginInvoke(() =>
                    {
                        Interlocked.Exchange(ref _framePending, 0);
                        if (token.IsCancellationRequested || IsDisposed || (!_uiVisible && !_savePhotos))
                            pending.Dispose();
                        else ShowFrame(pending);
                    });
                }
                catch (InvalidOperationException)
                {
                    pending?.Dispose();
                    Interlocked.Exchange(ref _framePending, 0);
                }
            }
        }
    }

    static StreamWriter? OpenDiagnostics()
    {
        if (Environment.GetEnvironmentVariable("SEE_ME_LOG") != "1") return null;
        try { return new StreamWriter(AppPaths.File("diagnostics.csv"), true); }
        catch (IOException) { return null; }
    }
}
