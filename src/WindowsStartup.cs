using Microsoft.Win32;

namespace SeeMe;

// Run is the source of truth. The marker applies the default once, even if
// the user later removes the Run entry outside See Me.
internal sealed class WindowsStartup(RegistryKey root, string executable)
{
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string Name = "SeeMe";
    const string Settings = @"Software\SeeMe";
    const string Initialized = "StartupInitialized";
    public const string TrayArgument = "--tray";

    string Command
    {
        get
        {
            string command = $"\"{executable}\" {TrayArgument}";
            if (command.Length > 260)
                throw new InvalidOperationException("Move See Me to a shorter path to start it with Windows.");
            return command;
        }
    }

    bool Registered(RegistryKey? key)
    {
        var value = key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value == null) return false;
        if (value is string text && string.Equals(text, Command, StringComparison.OrdinalIgnoreCase))
            return true;
        throw new InvalidOperationException("Another startup entry already uses the name SeeMe.");
    }

    public bool IsEnabled()
    {
        using var key = root.OpenSubKey(RunKey);
        return Registered(key);
    }

    public void Initialize()
    {
        using var settings = root.CreateSubKey(Settings);
        if (settings.GetValue(Initialized) != null) return;
        Register(true);
        settings.SetValue(Initialized, 1, RegistryValueKind.DWord);
    }

    public void SetEnabled(bool enable)
    {
        using var settings = root.CreateSubKey(Settings);
        settings.SetValue(Initialized, 1, RegistryValueKind.DWord);
        Register(enable);
    }

    void Register(bool enable)
    {
        using var key = enable ? root.CreateSubKey(RunKey) : root.OpenSubKey(RunKey, writable: true);
        if (Registered(key) == enable) return;
        if (enable) key!.SetValue(Name, Command, RegistryValueKind.String);
        else key!.DeleteValue(Name, throwOnMissingValue: false);
    }
}
