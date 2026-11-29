using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static TaskbarWidget.Native;

namespace TaskbarWidget;

/// <summary>
/// The strip window: a layered child of the LG's taskbar (Shell_SecondaryTrayWnd), painted with
/// UpdateLayeredWindow, right-aligned next to the clock (spec 2.1, 4.5).
/// It lives in Explorer's window tree, so everything here must be quick and must never block.
/// </summary>
internal sealed class Strip : IDisposable
{
    const int ClockReservePx = 110, ClockGapPx = 8;

    public IntPtr Taskbar { get; }
    public IntPtr Handle { get; private set; }
    string? _lastKey;

    Strip(IntPtr taskbar, IntPtr handle) { Taskbar = taskbar; Handle = handle; }

    /// <summary>Creates the strip and parents it to the taskbar; null if that fails (retried next tick).</summary>
    public static Strip? TryCreate(IntPtr taskbar, string windowClass)
    {
        IntPtr hwnd = CreateWindowExW(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, windowClass, "TaskbarWidgetStrip",
            WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero) { Log.Info($"CreateWindowEx failed, error {Marshal.GetLastWin32Error()}"); return null; }

        // Style must become WS_CHILD before SetParent (SetParent docs). SetParent can fail transiently
        // (error 87); don't sleep and retry here, because this thread is now tied to Explorer's input.
        SetWindowLongPtrW(hwnd, GWL_STYLE, (IntPtr)(WS_CHILD | WS_CLIPSIBLINGS));
        SetParent(hwnd, taskbar);
        int error = Marshal.GetLastWin32Error();
        if (GetAncestor(hwnd, GA_PARENT) != taskbar)
        {
            Log.Info($"SetParent to taskbar {taskbar} failed, error {error}; will retry");
            DestroyWindow(hwnd);
            return null;
        }
        return new Strip(taskbar, hwnd);
    }

    public bool IsAttached => IsWindow(Taskbar) && IsWindow(Handle) && GetAncestor(Handle, GA_PARENT) == Taskbar;

    /// <summary>Lays out and repaints if anything changed: the view, the taskbar's size, DPI or theme.</summary>
    public void Update(StripView view)
    {
        GetClientRect(Taskbar, out var bar);
        bool vertical = bar.Height > bar.Width;
        if (!IsWindowVisible(Taskbar) || bar.Width <= 0 || bar.Height <= 0 || vertical) { Hide(); return; }

        uint dpi = GetDpiForWindow(Taskbar);
        float scale = (dpi == 0 ? 96 : dpi) / 96f;
        bool light = IsLightTheme();
        string key = $"{bar.Width}x{bar.Height}|{scale}|{light}|{view}";
        if (key == _lastKey) { KeepOnTop(); return; }

        using var bitmap = StripRenderer.Render(view, scale, bar.Height, light);
        int x = bar.Width - (int)Math.Round(ClockReservePx * scale) - bitmap.Width - (int)Math.Round(ClockGapPx * scale);
        if (x < 0) { Hide(); return; }

        SetWindowPos(Handle, IntPtr.Zero /* HWND_TOP */, x, 0, bitmap.Width, bitmap.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        Paint(bitmap);
        _lastKey = key;
    }

    /// <summary>
    /// Explorer adds its own content windows to the taskbar (notably while it starts up after a restart),
    /// and a window created after ours covers the strip. The topmost child is the parent's first child.
    /// </summary>
    void KeepOnTop()
    {
        IntPtr top = GetWindow(Taskbar, GW_CHILD);
        // Zero means Windows isn't showing us the taskbar's children right now (it does this while Start is
        // open on the LG); nothing is known to be covering the strip, so leave it alone.
        if (top == Handle || top == IntPtr.Zero) return;
        Log.Info($"Strip was covered by another taskbar window ({Describe(top)}); raising it");
        SetWindowPos(Handle, IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    static string Describe(IntPtr hwnd) => hwnd == IntPtr.Zero ? "none" : $"{ClassName(hwnd)} {hwnd}";

    void Hide()
    {
        if (_lastKey is null) return;
        ShowWindow(Handle, SW_HIDE);
        _lastKey = null;
    }

    void Paint(Bitmap bitmap)
    {
        IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen);
        IntPtr hbitmap = bitmap.GetHbitmap(Color.FromArgb(0)), previous = SelectObject(memory, hbitmap);
        try
        {
            var size = new SIZE { cx = bitmap.Width, cy = bitmap.Height };
            var source = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            if (!UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, memory, ref source, 0, ref blend, ULW_ALPHA))
                Log.Info($"UpdateLayeredWindow failed, error {Marshal.GetLastWin32Error()}");
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(hbitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    static bool IsLightTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    public void Dispose()
    {
        if (Handle != IntPtr.Zero && IsWindow(Handle)) DestroyWindow(Handle);
        Handle = IntPtr.Zero;
    }
}
