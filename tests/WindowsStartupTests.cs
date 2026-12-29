using Microsoft.Win32;
using Xunit;

namespace SeeMe.Tests;

public sealed class WindowsStartupTests : IDisposable
{
    readonly string _path = $@"Software\SeeMe-Startup-Test-{Guid.NewGuid():N}";
    readonly RegistryKey _root;
    readonly WindowsStartup _startup;

    public WindowsStartupTests()
    {
        _root = Registry.CurrentUser.CreateSubKey(_path);
        _startup = new WindowsStartup(_root, @"C:\Мои программы\See Me\see-me.exe");
    }

    [Fact]
    public void FirstLaunchEnablesTrayStartupWithoutOptingIntoTheCamera()
    {
        Assert.False(_startup.IsEnabled());
        _startup.Initialize();
        _startup.Initialize();
        Assert.True(_startup.IsEnabled());
        using var key = _root.OpenSubKey(WindowsStartup.RunKey)!;
        Assert.Equal("\"C:\\Мои программы\\See Me\\see-me.exe\" --tray", key.GetValue(WindowsStartup.Name));
        Assert.False(new Preferences().StartCamera);
    }

    [Fact]
    public void RemembersDisableAndExternalRemovalAcrossLaunches()
    {
        _startup.Initialize();
        _startup.SetEnabled(false);
        _startup.Initialize();
        Assert.False(_startup.IsEnabled());
        _startup.SetEnabled(true);
        using var key = _root.OpenSubKey(WindowsStartup.RunKey, writable: true)!;
        key.DeleteValue(WindowsStartup.Name);
        _startup.Initialize();
        Assert.False(_startup.IsEnabled());
    }

    [Fact]
    public void DoesNotReplaceAnotherCopyOrChangeOtherStartupEntries()
    {
        using var key = _root.CreateSubKey(WindowsStartup.RunKey);
        key.SetValue("Other", "keep");
        key.SetValue(WindowsStartup.Name, "different.exe");
        Assert.Throws<InvalidOperationException>(() => _startup.Initialize());
        Assert.Throws<InvalidOperationException>(() => _startup.SetEnabled(false));
        Assert.Throws<InvalidOperationException>(() => _startup.SetEnabled(true));
        Assert.Equal("different.exe", key.GetValue(WindowsStartup.Name));
        Assert.Equal("keep", key.GetValue("Other"));
    }

    [Fact]
    public void InvalidCommandCanBeRetriedAtAShorterPath()
    {
        var longPath = new WindowsStartup(_root, @"C:\" + new string('x', 250) + ".exe");
        Assert.Throws<InvalidOperationException>(() => longPath.Initialize());
        Assert.False(_startup.IsEnabled());
        _startup.Initialize();
        Assert.True(_startup.IsEnabled());
    }

    public void Dispose()
    {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
    }
}
