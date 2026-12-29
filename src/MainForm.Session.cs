using OpenCvSharp;
using Windows.Media.Control;

namespace SeeMe;

public sealed partial class MainForm
{
    async Task LoadModelsAsync(CancellationToken token)
    {
        if (_models != null) return;
        Cv2.SetNumThreads(Math.Min(4, Environment.ProcessorCount));
        EnsureSounds();
        foreach (var model in Models.All)
        {
            _video.Placeholder = $"Preparing {model.File}…";
            _video.Invalidate();
            await ModelStore.Default.EnsureAsync(model, token);
        }
        _video.Placeholder = "Loading detection models…";
        _video.Invalidate();
        var loaded = await Task.Run(() => DetectionModels.Load(AppPaths.Data), token);
        if (token.IsCancellationRequested) { loaded.Dispose(); return; }
        _models = loaded;
        try { _smtc = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch { _mediaLog.Add("Windows media sessions unavailable", SideColor); }
    }

    async Task ToggleAsync()
    {
        if (_preview || _loading) return;
        if (_running || _lidStopped)
        {
            _lidStopped = false;
            StopCapture();
            ResumeIfWePaused();
            return;
        }
        await StartCaptureAsync(_cameraBox.SelectedIndex);
    }

    async Task OnCameraChangedAsync()
    {
        if (!_running || _loading) return;
        StopCapture();
        await StartCaptureAsync(_cameraBox.SelectedIndex);
    }

    static (MjpgCamera? Mjpg, VideoCapture? Capture) OpenCamera(int index, bool fallback)
    {
        static int Setting(string key, int defaultValue) =>
            int.TryParse(Environment.GetEnvironmentVariable(key), out int v) && v > 0 ? v : defaultValue;
        int width = Setting("SEE_ME_CAM_W", 1280), height = Setting("SEE_ME_CAM_H", 720);
        var mjpg = MjpgCamera.Open(index, width, height);
        if (mjpg != null || !fallback) return (mjpg, null);
        var camera = new VideoCapture(index, VideoCaptureAPIs.DSHOW);
        try
        {
            if (!camera.IsOpened()) throw new InvalidOperationException("Cannot open the selected camera.");
            camera.Set(VideoCaptureProperties.FrameWidth, width);
            camera.Set(VideoCaptureProperties.FrameHeight, height);
            if (Environment.GetEnvironmentVariable("SEE_ME_CAM_YUY2") != "1")
                camera.Set(VideoCaptureProperties.FourCC, VideoWriter.FourCC('M', 'J', 'P', 'G'));
            int fps = Setting("SEE_ME_CAM_FPS", 0);
            if (fps > 0) camera.Set(VideoCaptureProperties.Fps, fps);
            return (null, camera);
        }
        catch { camera.Dispose(); throw; }
    }

    async Task StartCaptureAsync(int index, bool fallback = true)
    {
        if (_running || _loading || _preview || index < 0 || _lifetime.IsCancellationRequested) return;
        if (_lidOpen == 0) { _lidStopped = true; SetToggleVisual(true); return; }
        _loading = true;
        _toggle.Enabled = _cameraBox.Enabled = false;
        var token = _lifetime.Token;
        try
        {
            await _cleanup.WaitAsync(TimeSpan.FromSeconds(5), token);
            await LoadModelsAsync(token);
            token.ThrowIfCancellationRequested();
            if (_lidOpen == 0) { _lidStopped = true; return; }
            _video.Placeholder = "Opening camera…";
            _video.Invalidate();
            var (mjpg, capture) = await Task.Run(() => OpenCamera(index, fallback), token);
            if (token.IsCancellationRequested || _lidOpen == 0)
            {
                mjpg?.Dispose();
                capture?.Dispose();
                _lidStopped = _lidOpen == 0;
                return;
            }
            if (mjpg == null && capture == null) return;
            _log.Add(mjpg == null ? "DirectShow camera connected" :
                $"Camera connected · {mjpg.Width}×{mjpg.Height} MJPG", Accent);
            _lastBody = _lastYolo = _lastFace = _lastRealFace = DateTime.MinValue;
            _absentLooks = 0;
            _camDown = _lensCovered = _haveAngles = _mouthOpen = false;
            _gesture = _faceCount = 0;
            _fps = 0;
            _policy.ResetCamera();
            _running = true;
            _lidStopped = false;
            var session = _cts = new CancellationTokenSource();
            _worker = Task.Run(() =>
            {
                using (mjpg)
                using (capture)
                    CaptureLoop(mjpg, capture, session.Token);
            });
            _ = ObserveCaptureAsync(_worker, session);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _video.Placeholder = "Could not start. Check Activity and try again.";
            _video.Invalidate();
            _log.Add(ex.Message, SideColor);
            if (fallback) { _lidStopped = false; ResumeIfWePaused(); }
            if (!Visible) RestoreFromTray();
        }
        finally
        {
            _loading = false;
            if (!IsDisposed)
            {
                _toggle.Enabled = _cameraBox.Enabled = true;
                _learnBtn.Enabled = _running;
                SetToggleVisual(_running || _lidStopped);
            }
        }
    }

    async Task ObserveCaptureAsync(Task worker, CancellationTokenSource session)
    {
        try { await worker; }
        catch (Exception ex)
        {
            if (_cts != session || IsDisposed) return;
            _log.Add("Camera stopped — " + ex.Message, SideColor);
            StopCapture();
            ResumeIfWePaused();
        }
    }

    void StopCapture()
    {
        _running = false;
        if (_cts is { } session && _worker is { } worker)
        {
            _cts = null;
            _worker = null;
            session.Cancel();
            // Only the worker owns the native camera handles. A slow read may
            // finish after Stop. A new camera waits for that worker to exit.
            _cleanup = worker.ContinueWith(_ => session.Dispose(), TaskScheduler.Default);
        }
        _camDown = _lensCovered = false;
        _learnBtn.Enabled = false;
        Interlocked.Exchange(ref _learnEmptyDeadline, 0);
        _video.Placeholder = "Camera off";
        ShowFrame(null);
        SetToggleVisual(false);
    }
}
