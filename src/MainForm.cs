using System.Linq;
using Windows.Media.Control;

namespace SeeMe;

public sealed partial class MainForm : Form
{
    // ---- palette: Material 3 color roles (tokens in MainForm.M3.cs) ----
    static readonly Color BgDark = M3.Surface;
    static readonly Color Accent = M3.Primary;
    static readonly Color WatchColor = M3.Watch;
    static readonly Color AwayColor = M3.Away;
    static readonly Color SideColor = M3.Side;
    static readonly Color OffColor = M3.Off;
    static readonly Color TextDim = M3.OnSurfaceVariant;

    // Flip these to -1 if the live left/right or up/down labels read backwards on your camera.
    const float YawSign = 1f;     // +1 means yaw>0 → "right"
    const float PitchSign = 1f;   // +1 means pitch>0 → "down"

    // ---- ui ----
    readonly VideoView _video = new();
    readonly Dashboard _dash = new();
    readonly M3Button _toggle = new() { Caption = "Stop", Glyph = M3.IcStop };
    readonly M3Button _learnBtn = new() { Style = M3Button.Kind.Tonal, Caption = "Learn empty room", Glyph = M3.IcFocus };
    readonly M3Select _cameraBox = new() { Label = "Camera" };
    readonly M3Switch _autoMedia = new();
    readonly M3AppBar _appBar = new();
    readonly NotifyIcon _tray = new();
    bool _reallyClose;
    volatile bool _savePhotos;

    GlobalSystemMediaTransportControlsSessionManager? _smtc;   // real OS media session
    readonly EventLog _log = new();
    readonly EventLog _mediaLog = new() { Title = "MEDIA" };

    readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 200 };
    readonly CancellationTokenSource _lifetime = new();
    readonly Preferences _prefs;
    readonly bool _preview;
    static string SettingsPath => AppPaths.File("settings.json");
    bool _loading;

    public MainForm() : this(false) { }

    internal MainForm(bool preview, bool startInTray = false)
    {
        _preview = preview;
        _prefs = preview ? new() : Preferences.Load(SettingsPath);
        _savePhotos = _prefs.EventPhotos;
        Text = "See Me";
        Icon = LoadAppIcon();
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new System.Drawing.Size(900, 760);
        Size = new System.Drawing.Size(1000, 900);
        BackColor = BgDark;
        ForeColor = M3.OnSurface;
        Font = M3.BodyMedium;
        DoubleBuffered = true;

        BuildUi();
        SetToggleVisual(false);
        _learnBtn.Enabled = false;
        _video.Placeholder = "Choose a camera and press Start";
        SetState("Camera off", OffColor);
        _dash.Headline = _stateText;
        _appBar.Stats = "Camera off";
        _log.Add("Ready · processing stays on this PC", Accent);
        if (preview || !File.Exists(AppPaths.File(Models.Lbf.File)))
            _log.Add("First start downloads 120 MB of detection models", TextDim);
        _mediaLog.Add(_prefs.AutoMedia ? "Auto-pause enabled" : "Auto-pause off", TextDim);
        if (preview)
        {
            _cameraBox.Items.Add("Integrated camera");
            _cameraBox.SelectedIndex = 0;
            return;
        }

        bool hideAtLaunch = startInTray || _prefs.StartCamera;
        if (hideAtLaunch)
        {
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
        }
        SetUpTray();
        foreach (var camera in MjpgCamera.ListCameras()) _cameraBox.Items.Add(camera);
        if (_cameraBox.Items.Count == 0) _cameraBox.Items.Add("Default camera");
        _cameraBox.SelectedIndex = 0;
        Shown += async (_, _) =>
        {
            if (hideAtLaunch) HideToTray();
            if (_prefs.StartCamera) await ToggleAsync();
        };
        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        FormClosing += OnClosing;
        _uiTimer.Tick += (_, _) => RefreshStatus();
        _uiTimer.Start();
    }

    void SavePreferences()
    {
        if (_preview) return;
        try { _prefs.Save(SettingsPath); }
        catch (Exception ex) { _log.Add("Settings not saved — " + ex.Message, AwayColor); }
    }

    void AddStartupOption(ContextMenuStrip menu)
    {
        var startup = new WindowsStartup(Microsoft.Win32.Registry.CurrentUser, Application.ExecutablePath);
        var item = new ToolStripMenuItem("Start with Windows");
        void RefreshCheck()
        {
            try
            {
                item.Checked = startup.IsEnabled();
                item.Enabled = true;
                item.ToolTipText = "Open See Me in the tray when you sign in.";
            }
            catch (Exception ex)
            {
                item.Enabled = item.Checked = false;
                item.ToolTipText = ex.Message;
            }
        }
        try { startup.Initialize(); }
        catch (Exception ex) { _log.Add("Windows startup unavailable — " + ex.Message, AwayColor); }
        menu.Opening += (_, _) => RefreshCheck();
        item.Click += (_, _) =>
        {
            try { startup.SetEnabled(!item.Checked); }
            catch (Exception ex) { _log.Add("Could not change Windows startup — " + ex.Message, AwayColor); }
            RefreshCheck();
        };
        menu.Items.Add(item);
    }

    void SetUpTray()
    {
        var menu = M3.Menu();
        void Option(string caption, bool initial, Action<bool> changed)
        {
            var item = new ToolStripMenuItem(caption) { Checked = initial, CheckOnClick = true };
            item.CheckedChanged += (_, _) => { changed(item.Checked); SavePreferences(); };
            menu.Items.Add(item);
        }
        menu.Items.Add("Open See Me", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Learn empty room (step away, 8 s)", null, (_, _) => RequestLearnEmpty());
        menu.Items.Add(new ToolStripSeparator());
        AddStartupOption(menu);
        Option("Start camera in tray on launch", _prefs.StartCamera, v => _prefs.StartCamera = v);
        Option("Save local photos on pause and resume", _prefs.EventPhotos, v => _savePhotos = _prefs.EventPhotos = v);
        Option("Mute sound when the lid closes", _prefs.MuteOnLidClose, v => _prefs.MuteOnLidClose = v);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Minimize primary monitor now", null, (_, _) => MinimizePrimaryMonitor());
        Option("Ctrl+Alt+D minimizes primary monitor", _prefs.MinimizeShortcut, v => { _prefs.MinimizeShortcut = v; UpdateShortcut(); });
        Option("Corner click minimizes primary monitor", _prefs.CornerClick, v => { _prefs.CornerClick = v; UpdateCornerHook(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit See Me", null, (_, _) => { _reallyClose = true; Close(); });
        _tray.Icon = LoadAppIcon(32);
        _tray.Text = "See Me";
        _tray.Visible = true;
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => RestoreFromTray();
    }

    void HideToTray() { _uiVisible = false; Hide(); }
    internal void RestoreFromTray()
    {
        if (InvokeRequired) { BeginInvoke(RestoreFromTray); return; }
        ShowInTaskbar = true;
        Show();
        _uiVisible = true;
        WindowState = FormWindowState.Normal;

        // a minimized-start can leave the window collapsed to a tiny size — restore a
        // sensible size so it doesn't "open very small"
        var waFull = Screen.PrimaryScreen!.WorkingArea;
        if (Width < MinimumSize.Width || Height < MinimumSize.Height)
            Size = new System.Drawing.Size(
                Math.Min(980, waFull.Width - 40), Math.Min(880, waFull.Height - 40));

        // make sure it's actually on a visible screen (a minimized-start can leave
        // the window parked off-screen, so it "opens" where you can't see it)
        var wa = Screen.PrimaryScreen!.WorkingArea;
        if (Left < wa.Left || Top < wa.Top || Left > wa.Right - 120 || Top > wa.Bottom - 120)
            Location = new System.Drawing.Point(
                wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

        Activate();
        BringToFront();
        TopMost = true; TopMost = false;   // force to foreground (no taskbar button to click)
        Focus();
    }

    void OnClosing(object? sender, FormClosingEventArgs e)
    {
        // X / close → minimise to tray instead of quitting; use tray "Exit" to really quit
        if (!_reallyClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _uiTimer.Stop();
        _uiTimer.Dispose();
        _lifetime.Cancel();
        if (!File.Exists(LidPausedFile)) ResumeIfWePaused();
        StopCapture();
        _tray.Visible = false;
        _tray.ContextMenuStrip?.Dispose();
        _tray.Icon?.Dispose();
        _tray.Dispose();
        var models = _models;
        if (models != null) _ = _cleanup.ContinueWith(_ => models.Dispose(), TaskScheduler.Default);
    }
    static Icon LoadAppIcon(int size = 0)
    {
        try
        {
            using var s = AppPaths.Resource("see-me.ico");
            if (s != null)
                return size > 0 ? new Icon(s, size, size) : new Icon(s);
        }
        catch { }
        return (Icon)SystemIcons.Application.Clone();
    }
    void ShowFrame(Bitmap? bmp)
    {
        var old = _video.Image;
        _video.Image = bmp;
        old?.Dispose();
    }

    void RefreshStatus()
    {
        // the capture loop watches this: hidden → 1 fps and presence-only work
        _uiVisible = Visible && WindowState != FormWindowState.Minimized;

        // generous grace so a brief occlusion (scratching, hand near face) isn't "left"
        bool recent = (DateTime.UtcNow - _lastFace) < TimeSpan.FromMilliseconds(1800 + _periodMs * 2);
        if (_loading) return;
        if (!_running && !_uiVisible) return;
        if (!_running) SetState(_lidStopped ? "Lid closed — camera paused" : "Camera off", OffColor);
        else if (_camDown) SetState("Camera reconnecting…", AwayColor);
        else if (_lensCovered) SetState("Camera covered", OffColor);
        else if (!recent) SetState("No one in view", OffColor);

        bool live = _running && recent;
        bool angles = live && _haveAngles;

        // log on coarse state-colour change (present/absent, watching/away/side)
        if (_running && _stateArgb != _lastLogArgb &&
            (DateTime.UtcNow - _lastStateLog).TotalMilliseconds > 1200)   // rate-limit, no spam
        {
            _lastLogArgb = _stateArgb;
            _lastStateLog = DateTime.UtcNow;
            _log.Add(_stateText, Color.FromArgb(_stateArgb));
        }

        // media control keys off REAL detection only (face OR full body — not the
        // hand/hold fallbacks), so a false "present" can't stop it from pausing when you
        // actually leave, yet a covered/turned face no longer counts as "gone".
        var nowUtc = DateTime.UtcNow;
        bool present = _running && (
            (nowUtc - _lastRealFace).TotalMilliseconds < FaceFreshMs ||
            (nowUtc - _lastBody).TotalMilliseconds < BodyFreshMs);   // + PauseAfterMs = leave→pause
        var (mtext, mplaying) = _running ? MediaStatus() : ("no media", false);
        if (mplaying) _lastPlayingUtc = nowUtc;
        UpdateMediaControl(present, mplaying, nowUtc);
        if (!_uiVisible) return;

        float dy = _yaw * YawSign, dp = _pitch * PitchSign;

        _dash.Running = _running;
        _dash.Present = live;
        _dash.HaveAngles = angles;
        _dash.Headline = _stateText;
        _dash.StateColor = Color.FromArgb(_stateArgb);

        // show the "learn empty room" countdown prominently while it's pending
        long learnDl = System.Threading.Interlocked.Read(ref _learnEmptyDeadline);
        if (learnDl != 0)
        {
            int secs = Math.Max(0, (int)Math.Ceiling(
                (new DateTime(learnDl, DateTimeKind.Utc) - DateTime.UtcNow).TotalSeconds));
            _dash.Headline = $"Learning empty room — step away… {secs}";
            _dash.StateColor = SideColor;
        }
        _dash.Yaw = dy; _dash.Pitch = dp; _dash.Roll = _roll;
        _dash.Watching = angles && Color.FromArgb(_stateArgb).ToArgb() == WatchColor.ToArgb();
        _dash.Side = angles && Math.Abs(_yaw) > 45;
        _dash.LookLeft = angles && dy < -12 && !_dash.Side;
        _dash.LookRight = angles && dy > 12 && !_dash.Side;
        _dash.Up = angles && dp < -10;
        _dash.Down = angles && dp > 10;
        _dash.MouthOpen = live && _mouthOpen;
        _dash.Body = _running && (nowUtc - _lastBody).TotalMilliseconds < Math.Max(1500, BodyFreshMs);
        _dash.Gesture = _running ? _gesture : 0;
        _dash.Invalidate();

        // log gesture detections (feedback)
        if (_running && _gesture != _lastGestureLogged)
        {
            _lastGestureLogged = _gesture;
            if (_gesture != 0)
                _log.Add("Gesture: " + (_gesture == 1 ? "FIST" : _gesture == 2 ? "V" : "OPEN"), Accent);
        }

        // (fist → Play/Pause trigger disabled; FIST is still shown as a state)

        // log mouth open/close transitions
        if (live && _mouthOpen != _mouthWasOpen)
        {
            _mouthWasOpen = _mouthOpen;
            _log.Add(_mouthOpen ? "Mouth open" : "Mouth closed",
                _mouthOpen ? SideColor : TextDim);
        }
        else if (!live) _mouthWasOpen = false;

        _appBar.Dot = live ? Color.FromArgb(_stateArgb) : M3.Off;
        _appBar.Stats = !_running ? "Camera off" : $"{_fps:0.0} fps  ·  {_faceCount} {(_faceCount == 1 ? "face" : "faces")}";

        _appBar.MediaText = mtext.Length > 0 ? char.ToUpper(mtext[0]) + mtext[1..] : mtext;
        _appBar.MediaPlaying = mplaying;
        _appBar.Invalidate();
    }

    void SetState(string text, Color color)
    {
        _stateText = text;
        _stateArgb = color.ToArgb();
    }
}
