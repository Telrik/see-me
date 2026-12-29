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
                return frame.Empty() || icon == null || font == null ? 1 : 0;
            }
            catch { return 1; }
        }

        using var mutex = new Mutex(true, @"Local\SeeMe.Instance", out bool created);
        if (!created)
        {
            if (EventWaitHandle.TryOpenExisting(ShowEvent, out var existing))
                using (existing) existing.Set();
            return 0;
        }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent);
        Directory.CreateDirectory(AppPaths.Data);
        using var window = new MainForm();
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
