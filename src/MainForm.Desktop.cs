using System.Runtime.InteropServices;

namespace SeeMe;

public sealed partial class MainForm
{
    delegate bool EnumWinProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWinProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    const int GWL_STYLE = -16, GWL_EXSTYLE = -20, SW_MINIMIZE = 6;
    const int WS_CAPTION = 0x00C00000, WS_EX_TOOLWINDOW = 0x00000080;
    const int WM_HOTKEY = 0x0312, HotkeyId = 0xA17;
    const uint MOD_CONTROL = 0x0002, MOD_ALT = 0x0001, VK_D = 0x44;

    // ---- global mouse hook: bottom-right "Show desktop" corner → minimize primary only ----
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x; public int y; }
    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
    delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string? name);
    const int WH_MOUSE_LL = 14, WM_LBUTTONDOWN = 0x0201;

    IntPtr _mouseHook = IntPtr.Zero;
    LowLevelMouseProc? _mouseProc;   // kept alive to prevent GC
    static bool InShowDesktopCorner(int x, int y)
    {
        var b = Screen.PrimaryScreen!.Bounds;
        int tbH = b.Bottom - Screen.PrimaryScreen.WorkingArea.Bottom;   // taskbar height (bottom taskbar)
        if (tbH <= 0) tbH = 48;
        return x >= b.Right - 14 && x < b.Right && y >= b.Bottom - tbH && y < b.Bottom;
    }

    IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _prefs.CornerClick && wParam == WM_LBUTTONDOWN)
        {
            var d = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            if (InShowDesktopCorner(d.pt.x, d.pt.y))
            {
                try { BeginInvoke(MinimizePrimaryMonitor); } catch { }
                return (IntPtr)1;   // swallow the click so Windows' "show desktop" doesn't fire
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    void MinimizePrimaryMonitor()
    {
        var targets = new System.Collections.Generic.List<IntPtr>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h) || IsIconic(h)) return true;
            if (GetWindowTextLength(h) == 0) return true;
            if ((GetWindowLong(h, GWL_STYLE) & WS_CAPTION) != WS_CAPTION) return true;   // real titled window
            if ((GetWindowLong(h, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;     // skip tool windows
            if (h == Handle) return true;                                                // skip See Me itself
            try { if (Screen.FromHandle(h).Primary) targets.Add(h); } catch { }
            return true;
        }, IntPtr.Zero);
        foreach (var h in targets) ShowWindow(h, SW_MINIMIZE);
    }

    bool _shortcutRegistered;
    void UpdateShortcut()
    {
        if (_shortcutRegistered) UnregisterHotKey(Handle, HotkeyId);
        _shortcutRegistered = _prefs.MinimizeShortcut && RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT | 0x4000, VK_D);
        if (_prefs.MinimizeShortcut && !_shortcutRegistered) _log.Add("Ctrl+Alt+D is in use", SideColor);
    }

    void UpdateCornerHook()
    {
        if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
        _mouseHook = IntPtr.Zero;
        if (!_prefs.CornerClick) return;
        _mouseProc ??= MouseHookProc;
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(null), 0);
        if (_mouseHook == IntPtr.Zero) _log.Add("Corner action unavailable", SideColor);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        M3.StyleWindow(Handle);
        if (_preview || _prefs == null) return;
        UpdateShortcut();
        UpdateCornerHook();
        RegisterLid();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_shortcutRegistered) UnregisterHotKey(Handle, HotkeyId);
        _shortcutRegistered = false;
        if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
        _mouseHook = IntPtr.Zero;
        UnregisterLid();
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId) MinimizePrimaryMonitor();
        if (m.Msg == WM_POWERBROADCAST) OnPowerBroadcast(ref m);
        base.WndProc(ref m);
    }
}
