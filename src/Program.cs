namespace SeeMe;

internal static class AppPaths
{
    public static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeeMe");
    public static string File(string name) => Path.Combine(Data, name);
    public static Stream? Resource(string name) => typeof(AppPaths).Assembly.GetManifestResourceStream(name);
}

internal static class Program
{
    const string ShowEvent = @"Local\SeeMe.Show";

    // Optional offline smoke test, including native dependencies from the bundle.
    static bool CheckInference(string directory)
    {
        foreach (var model in Models.All)
            if (!ModelStore.IsVerifiedAsync(Path.Combine(directory, model.File), model, default)
                    .GetAwaiter().GetResult()) return false;
        using var models = DetectionModels.Load(directory);
        var detector = models.Presence;
        using var input = new OpenCvSharp.Mat(360, 640, OpenCvSharp.MatType.CV_8UC3, OpenCvSharp.Scalar.All(114));
        using var frame = new DetectionFrame(detector.Faces, detector.People);
        frame.Analyze(input, force: true);
        _ = frame.People();
        // When a provider was explicitly requested, a silent fallback must fail this test.
        string? expected = Environment.GetEnvironmentVariable("SEE_ME_INFERENCE")?.ToLowerInvariant() switch
        {
            "directml" => "DirectML ",
            "onnx-cpu" => "ONNX CPU",
            "opencv" => "OpenCV",
            _ => null
        };
        return expected == null || (detector.FaceBackend.StartsWith(expected, StringComparison.Ordinal) &&
            detector.PersonBackend.StartsWith(expected, StringComparison.Ordinal));
    }

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        // Headless check for published builds. Never enumerate devices, request a
        // media session, read settings or register tray actions in this mode.
        if (args is ["--self-test"])
        {
            try
            {
                using var form = new MainForm(preview: true);
                using var frame = new OpenCvSharp.Mat(2, 2, OpenCvSharp.MatType.CV_8UC3, OpenCvSharp.Scalar.Black);
                using var icon = AppPaths.Resource("see-me.ico");
                using var font = AppPaths.Resource("MaterialIcons-Regular.ttf");
                if (frame.Empty() || icon == null || font == null) return 1;
                var directory = Environment.GetEnvironmentVariable("SEE_ME_TEST_MODELS");
                return string.IsNullOrEmpty(directory) || CheckInference(directory) ? 0 : 2;
            }
            catch { return 1; }
        }

        bool tray = args.Contains(WindowsStartup.TrayArgument, StringComparer.OrdinalIgnoreCase);
        using var mutex = new Mutex(true, @"Local\SeeMe.Instance", out bool created);
        if (!created)
        {
            if (!tray && EventWaitHandle.TryOpenExisting(ShowEvent, out var existing))
                using (existing) existing.Set();
            return 0;
        }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent);
        Directory.CreateDirectory(AppPaths.Data);
        using var window = new MainForm(preview: false, startInTray: tray);
        var registration = ThreadPool.RegisterWaitForSingleObject(show, (_, _) =>
        {
            try { window.BeginInvoke(window.RestoreFromTray); }
            catch (InvalidOperationException) { } // closing
        }, null, Timeout.Infinite, false);
        try { Application.Run(window); }
        finally { registration.Unregister(null); }
        return 0;
    }
}
