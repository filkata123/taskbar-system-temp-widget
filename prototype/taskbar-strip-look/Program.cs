// PROTOTYPE, throwaway. Answers: "What should the Widget look like on the second monitor's taskbar?"
// Four structurally different strip layouts, shown with FAKE numbers on every secondary taskbar
// (Shell_SecondaryTrayWnd), switchable from this console window. No sensors, no fan control.
//
// Run:  dotnet run --project prototype/taskbar-strip-look
// Keys: Left/Right = variant   P = placement   C = colour thresholds   S = cycle Preset
//       H = hot numbers        1-9 = show/hide strip on taskbar N      Q = quit
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

static class Program
{
    // ---------- state (printed after every change) ----------
    static readonly string[] Variants = { "A Inline", "B Columns", "C Minimal + Preset pill", "D Two lines" };
    static readonly string[] Placements = { "Right (left of clock)", "Left edge" };
    static readonly string[] Presets = { "Auto", "Gaming", "Custom" };
    static int variant = 3, placement, preset = 1;
    static bool colour = true, hot;
    static double cpu = 52, gpu = 61.4, sys = 39;
    static readonly Random rng = new();
    static readonly List<Strip> strips = new();
    static IntPtr controller;
    static uint WM_TASKBARCREATED;
    const uint WM_KEYCMD = 0x8000 + 1; // WM_APP + 1
    static readonly W.WndProc procDelegate = WndProc; // kept alive for the native side

    class Strip { public IntPtr Taskbar, Hwnd; public string Label = ""; public W.RECT Rect; public bool Shown = true; }

    [STAThread]
    static void Main(string[] args)
    {
        // Smoke-test flags (not needed for normal use): --variant N  --seconds N
        int ai = Array.IndexOf(args, "--variant"); if (ai >= 0) variant = int.Parse(args[ai + 1]);
        int pi = Array.IndexOf(args, "--preset"); if (pi >= 0) preset = int.Parse(args[pi + 1]);
        int si = Array.IndexOf(args, "--seconds"); int quitAfter = si >= 0 ? int.Parse(args[si + 1]) : 0;
        WM_TASKBARCREATED = W.RegisterWindowMessageW("TaskbarCreated");
        var wc = new W.WNDCLASSEX { cbSize = (uint)Marshal.SizeOf<W.WNDCLASSEX>(), lpfnWndProc = procDelegate, hInstance = W.GetModuleHandleW(null), lpszClassName = "ProtoStripClass" };
        W.RegisterClassExW(ref wc);
        // Hidden TOP-LEVEL controller (not message-only), so it receives TaskbarCreated.
        controller = W.CreateWindowExW(W.WS_EX_TOOLWINDOW, "ProtoStripClass", "ProtoStripController", W.WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        Build();
        W.SetTimer(controller, (IntPtr)1, 1000, IntPtr.Zero);
        if (!Console.IsInputRedirected) new Thread(ReadKeys) { IsBackground = true }.Start();
        if (quitAfter > 0) W.SetTimer(controller, (IntPtr)2, (uint)(quitAfter * 1000), IntPtr.Zero);
        PrintState();
        while (W.GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0) { W.TranslateMessage(ref msg); W.DispatchMessageW(ref msg); }
        foreach (var s in strips) W.DestroyWindow(s.Hwnd);
    }

    static void ReadKeys()
    {
        while (true) { var k = Console.ReadKey(true); W.PostMessageW(controller, WM_KEYCMD, (IntPtr)(int)k.Key, IntPtr.Zero); }
    }

    static IntPtr WndProc(IntPtr h, uint m, IntPtr wp, IntPtr lp)
    {
        try
        {
            if (h == controller)
            {
                if (m == W.WM_TIMER) { if (wp == (IntPtr)2) W.PostQuitMessage(0); else Tick(); return IntPtr.Zero; }
                if (m == WM_KEYCMD) { OnKey((ConsoleKey)(int)wp); return IntPtr.Zero; }
                if (m == WM_TASKBARCREATED) { Console.WriteLine("TaskbarCreated: rebuilding"); Build(); return IntPtr.Zero; }
            }
            if (m == W.WM_NCHITTEST && h != controller) return (IntPtr)(-1); // HTTRANSPARENT: clicks fall through
        }
        catch (Exception e) { Console.WriteLine("error: " + e.Message); }
        return W.DefWindowProcW(h, m, wp, lp);
    }

    static void OnKey(ConsoleKey k)
    {
        switch (k)
        {
            case ConsoleKey.RightArrow: variant = (variant + 1) % Variants.Length; break;
            case ConsoleKey.LeftArrow: variant = (variant + Variants.Length - 1) % Variants.Length; break;
            case ConsoleKey.P: placement = (placement + 1) % Placements.Length; break;
            case ConsoleKey.C: colour = !colour; break;
            case ConsoleKey.S: preset = (preset + 1) % Presets.Length; break;
            case ConsoleKey.H: hot = !hot; break;
            case ConsoleKey.Q: W.PostQuitMessage(0); return;
            default:
                int n = k - ConsoleKey.D1;
                if (k >= ConsoleKey.NumPad1 && k <= ConsoleKey.NumPad9) n = k - ConsoleKey.NumPad1;
                if (n >= 0 && n < strips.Count) strips[n].Shown = !strips[n].Shown; else return;
                break;
        }
        RenderAll();
        PrintState();
    }

    static void Tick()
    {
        // Rebuild if a taskbar went away or a new one appeared (Explorer restart, monitor change).
        int count = 0;
        W.EnumWindows((hw, _) => { if (ClassOf(hw) == "Shell_SecondaryTrayWnd") count++; return true; }, IntPtr.Zero);
        if (count != strips.Count || strips.Any(s => !W.IsWindow(s.Taskbar) || W.GetAncestor(s.Hwnd, 1) != s.Taskbar)) Build();
        // Fake readings: a gentle random walk, or hot values to see the thresholds.
        cpu = Walk(cpu, hot ? 82 : 52, 3); gpu = Walk(gpu, hot ? 84 : 62, 2.5); sys = Walk(sys, hot ? 47 : 39, 0.6);
        RenderAll();
    }

    static double Walk(double v, double centre, double step) => Math.Clamp(v + (rng.NextDouble() - 0.5) * step + (centre - v) * 0.2, 25, 99);

    static void Build()
    {
        foreach (var s in strips) W.DestroyWindow(s.Hwnd);
        var old = strips.ToList(); strips.Clear();
        var taskbars = new List<IntPtr>();
        W.EnumWindows((hw, _) => { if (ClassOf(hw) == "Shell_SecondaryTrayWnd") taskbars.Add(hw); return true; }, IntPtr.Zero);
        foreach (var tb in taskbars.OrderBy(t => { W.GetWindowRect(t, out var r); return r.Left; }))
        {
            var s = new Strip { Taskbar = tb, Label = MonitorLabel(tb) };
            s.Shown = old.FirstOrDefault(o => o.Label == s.Label)?.Shown ?? true;
            s.Hwnd = W.CreateWindowExW(W.WS_EX_LAYERED | W.WS_EX_NOACTIVATE | W.WS_EX_TOOLWINDOW, "ProtoStripClass", "ProtoStrip", W.WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, W.GetModuleHandleW(null), IntPtr.Zero);
            W.SetWindowLongPtrW(s.Hwnd, -16, (IntPtr)(W.WS_CHILD | W.WS_CLIPSIBLINGS)); // GWL_STYLE, before SetParent
            for (int i = 0; i < 5 && W.GetAncestor(s.Hwnd, 1) != tb; i++) { W.SetParent(s.Hwnd, tb); if (W.GetAncestor(s.Hwnd, 1) != tb) Thread.Sleep(250); }
            if (W.GetAncestor(s.Hwnd, 1) != tb) { Console.WriteLine($"SetParent failed for {s.Label}"); W.DestroyWindow(s.Hwnd); continue; }
            strips.Add(s);
        }
        if (strips.Count == 0) Console.WriteLine("No secondary taskbar found. Is the taskbar shown on all displays?");
        RenderAll();
    }

    static void RenderAll() { foreach (var s in strips) Render(s); }

    // ---------- drawing ----------
    static Color Fg => LightTheme() ? Color.FromArgb(20, 20, 20) : Color.White;
    static Color Dim => Color.FromArgb(165, Fg);
    static Color Temp(double t) => !colour ? Fg : t >= 80 ? Color.FromArgb(255, 107, 107) : t >= 65 ? Color.FromArgb(90, 165, 255) : Fg;
    static Color PresetColour => preset switch { 0 => Color.FromArgb(70, 140, 210), 1 => Color.FromArgb(214, 64, 69), _ => Color.FromArgb(140, 95, 210) };
    static string D(double t) => $"{Math.Round(t):0}°";

    static void Render(Strip s)
    {
        W.GetWindowRect(s.Taskbar, out s.Rect);
        if (!s.Shown || s.Rect.Width <= 0) { W.ShowWindow(s.Hwnd, 0); return; }
        float k = W.GetDpiForWindow(s.Taskbar) / 96f;
        int h = s.Rect.Height;
        int w;
        using (var probe = new Bitmap(1, 1)) using (var g = Graphics.FromImage(probe)) w = (int)Math.Ceiling(Draw(g, k, h, false)) + 2;
        using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.Transparent); Draw(g, k, h, true); }

        int x = placement == 0 ? s.Rect.Width - (int)(110 * k) - w - (int)(8 * k) : (int)(12 * k);
        W.SetWindowPos(s.Hwnd, IntPtr.Zero /*HWND_TOP*/, x, 0, w, h, W.SWP_NOACTIVATE | W.SWP_SHOWWINDOW);

        IntPtr screen = W.GetDC(IntPtr.Zero), mem = W.CreateCompatibleDC(screen);
        IntPtr hbm = bmp.GetHbitmap(Color.FromArgb(0)), oldBm = W.SelectObject(mem, hbm);
        var size = new W.SIZE { cx = w, cy = h }; var src = new W.POINT();
        var blend = new W.BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
        W.UpdateLayeredWindow(s.Hwnd, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
        W.SelectObject(mem, oldBm); W.DeleteObject(hbm); W.DeleteDC(mem); W.ReleaseDC(IntPtr.Zero, screen);
    }

    record Seg(string Text, Font Font, Color Colour, float GapAfter = 0);

    // Returns the width used. When paint is false it only measures.
    static float Draw(Graphics g, float k, int h, bool paint)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.SmoothingMode = SmoothingMode.AntiAlias;
        var fmt = StringFormat.GenericTypographic; fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        Font F(float px, FontStyle st = FontStyle.Regular) => new("Segoe UI", px * k, st, GraphicsUnit.Pixel);
        float gap = 9 * k;

        float Line(List<Seg> segs, float x0, float baselineMid, bool draw)
        {
            float x = x0;
            foreach (var sg in segs)
            {
                var sz = g.MeasureString(sg.Text, sg.Font, 1000, fmt);
                if (draw) using (var b = new SolidBrush(sg.Colour)) g.DrawString(sg.Text, sg.Font, b, x, baselineMid - sg.Font.GetHeight(g) / 2, fmt);
                x += sz.Width + sg.GapAfter;
            }
            return x - x0;
        }

        switch (variant)
        {
            case 0: // A Inline: one row, labelled
            {
                Font lab = F(12), val = F(13, FontStyle.Bold);
                var segs = new List<Seg> {
                    new("CPU ", lab, Dim), new(D(cpu), val, Temp(cpu), gap),
                    new("GPU ", lab, Dim), new(D(gpu), val, Temp(gpu), gap),
                    new("SYS ", lab, Dim), new(D(sys), val, Temp(sys), gap),
                    new("• ", lab, PresetColour), new(Presets[preset], lab, Fg) };
                return Line(segs, 1, h / 2f, paint);
            }
            case 1: // B Columns: small label above, big value below
            {
                Font lab = F(10), val = F(14, FontStyle.Bold);
                var cols = new (string L, string V, Color C)[] { ("CPU", D(cpu), Temp(cpu)), ("GPU", D(gpu), Temp(gpu)), ("SYS", D(sys), Temp(sys)), ("FAN", Presets[preset], Fg) };
                float x = 1, top = h / 2f - (lab.GetHeight(g) + val.GetHeight(g)) / 2;
                foreach (var c in cols)
                {
                    float cw = Math.Max(g.MeasureString(c.L, lab, 1000, fmt).Width, g.MeasureString(c.V, val, 1000, fmt).Width);
                    if (paint)
                    {
                        using var bl = new SolidBrush(Dim); using var bv = new SolidBrush(c.C);
                        g.DrawString(c.L, lab, bl, x + (cw - g.MeasureString(c.L, lab, 1000, fmt).Width) / 2, top, fmt);
                        g.DrawString(c.V, val, bv, x + (cw - g.MeasureString(c.V, val, 1000, fmt).Width) / 2, top + lab.GetHeight(g) - 1 * k, fmt);
                    }
                    x += cw + 12 * k;
                }
                return x - 12 * k;
            }
            case 2: // C Minimal: letter + value, Preset as a coloured pill
            {
                Font lab = F(11), val = F(14, FontStyle.Bold), pill = F(11, FontStyle.Bold);
                var segs = new List<Seg> {
                    new("C", lab, Dim, 2 * k), new(D(cpu), val, Temp(cpu), gap * 0.8f),
                    new("G", lab, Dim, 2 * k), new(D(gpu), val, Temp(gpu), gap * 0.8f),
                    new("S", lab, Dim, 2 * k), new(D(sys), val, Temp(sys), gap) };
                float x = 1 + Line(segs, 1, h / 2f, paint);
                string p = Presets[preset].ToUpperInvariant();
                var psz = g.MeasureString(p, pill, 1000, fmt);
                float pw = psz.Width + 12 * k, ph = pill.GetHeight(g) + 6 * k, py = h / 2f - ph / 2;
                if (paint)
                {
                    using var path = Rounded(x, py, pw, ph, ph / 2);
                    using var bb = new SolidBrush(PresetColour); g.FillPath(bb, path);
                    using var bt = new SolidBrush(Color.White); g.DrawString(p, pill, bt, x + 6 * k, h / 2f - pill.GetHeight(g) / 2, fmt);
                }
                return x + pw + 1;
            }
            default: // D Two lines: fixed-width grid, no Preset dot
            {
                // Column widths come from the WIDEST possible content ("88°", the longest Preset name),
                // not the current values, so the strip never changes width or moves.
                Font lab = F(11), val = F(12, FontStyle.Bold);
                float r1 = h / 2f - lab.GetHeight(g) / 2 - 1 * k, r2 = h / 2f + lab.GetHeight(g) / 2 + 1 * k;
                float W(List<Seg> segs) => Line(segs, 0, 0, false);
                // Labels get a shared column width, so the CPU and SYS values start at the same x.
                float lab1 = Math.Max(W(new() { new("CPU ", lab, Dim) }), W(new() { new("SYS ", lab, Dim) }));
                float valW = W(new() { new("88°", val, Fg) });
                float c1 = lab1 + valW;
                float c2 = Math.Max(W(new() { new("GPU ", lab, Dim) }) + valW, Presets.Max(pn => W(new() { new(pn, lab, Fg) })));
                Line(new() { new("CPU ", lab, Dim) }, 1, r1, paint); Line(new() { new(D(cpu), val, Temp(cpu)) }, 1 + lab1, r1, paint);
                Line(new() { new("SYS ", lab, Dim) }, 1, r2, paint); Line(new() { new(D(sys), val, Temp(sys)) }, 1 + lab1, r2, paint);
                float x2 = 1 + c1 + gap * 1.5f;
                Line(new() { new("GPU ", lab, Dim), new(D(gpu), val, Temp(gpu)) }, x2, r1, paint);
                Line(new() { new(Presets[preset], lab, Fg) }, x2, r2, paint);
                return x2 + c2;
            }
        }
    }

    static GraphicsPath Rounded(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath(); float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure();
        return p;
    }

    static bool LightTheme() => (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) as int?) == 1;

    // ---------- console ----------
    static void PrintState()
    {
        Console.WriteLine();
        Console.WriteLine($"Variant {Variants[variant]}  |  Placement {Placements[placement]}  |  Colour thresholds {(colour ? "on (65 blue, 80 red)" : "off")}  |  Preset {Presets[preset]}  |  Hot {(hot ? "on" : "off")}");
        for (int i = 0; i < strips.Count; i++)
        {
            var s = strips[i]; float k = W.GetDpiForWindow(s.Taskbar) / 96f;
            Console.WriteLine($"  [{i + 1}] {s.Label}  taskbar {s.Rect.Width}x{s.Rect.Height} at x={s.Rect.Left}, scale {k * 100:0}%  -> {(s.Shown ? "shown" : "hidden")}");
        }
        Console.WriteLine("Keys: Left/Right variant, P placement, C colours, S Preset, H hot, 1-9 toggle a taskbar, Q quit");
    }

    static string ClassOf(IntPtr hw) { var sb = new System.Text.StringBuilder(64); W.GetClassNameW(hw, sb, 64); return sb.ToString(); }

    static string MonitorLabel(IntPtr tb)
    {
        var mi = new W.MONITORINFOEX { cbSize = Marshal.SizeOf<W.MONITORINFOEX>() };
        W.GetMonitorInfoW(W.MonitorFromWindow(tb, 2), ref mi);
        var dd = new W.DISPLAY_DEVICE { cb = Marshal.SizeOf<W.DISPLAY_DEVICE>() };
        string model = W.EnumDisplayDevicesW(mi.szDevice, 0, ref dd, 0) ? (dd.DeviceID.Split('\\').ElementAtOrDefault(1) ?? dd.DeviceString) : "?";
        return $"{mi.szDevice} ({model})";
    }
}

static class W
{
    public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr wp, IntPtr lp);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public const uint WS_POPUP = 0x80000000, WS_CHILD = 0x40000000, WS_CLIPSIBLINGS = 0x04000000;
    public const uint WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
    public const uint WM_TIMER = 0x113, WM_NCHITTEST = 0x84, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEX { public uint cbSize, style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; public IntPtr hIconSm; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; public int Width => Right - Left; public int Height => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString; public uint StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID, DeviceKey; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern ushort RegisterClassExW(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] public static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] public static extern int GetMessageW(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] public static extern void PostQuitMessage(int c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32.dll")] public static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr fn);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SetWindowLongPtrW(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFOEX mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevicesW(string dev, uint i, ref DISPLAY_DEVICE dd, uint f);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, IntPtr pptDst, ref SIZE size, IntPtr src, ref POINT pptSrc, uint key, ref BLENDFUNCTION blend, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string n);
}
