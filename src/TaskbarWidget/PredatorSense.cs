using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using static TaskbarWidget.Native;

namespace TaskbarWidget;

/// <summary>
/// Finds and verifies PredatorSense's windows (spec 4.3). Everything here is specific to
/// PredatorSense desktop 3.0.3062 on this PC; see docs/portability.md and ADR 0001.
/// </summary>
internal static partial class PredatorSense
{
    /// <summary>Switching is locked to the version the probes verified. Bump only after re-running them.</summary>
    public const string VerifiedVersion = "3.0.3062.0";

    public const string UiTitle = "PredatorSense "; // trailing space is part of the title
    public const string UiClassPrefix = "HwndWrapper[PredatorSense.exe;";
    public const string AgentClass = "PSADMINAGENT";
    public const string AgentPath = @"C:\Program Files\Acer\PredatorSense Service\PSAdminAgent.exe";

    [GeneratedRegex(@"\\WindowsApps\\AcerIncorporated\.PredatorSenseDTV30_(?<version>[0-9.]+)_x64__48frkmn4z8aw4\\Win32\\PredatorSense\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex UiPathPattern();

    /// <summary>The package version in a PredatorSense UI process path, or null if the path isn't PredatorSense's.</summary>
    public static string? UiVersionFromPath(string? path)
    {
        if (path is null) return null;
        var m = UiPathPattern().Match(path);
        return m.Success ? m.Groups["version"].Value : null;
    }

    public readonly record struct Found(IntPtr Window, string? Problem);

    /// <summary>The open PredatorSense window, verified by title, class, process path and version.</summary>
    public static Found FindUiWindow()
    {
        IntPtr hit = IntPtr.Zero;
        string? problem = null;
        EnumWindows((hwnd, _) =>
        {
            if (WindowText(hwnd) != UiTitle) return true;
            if (!ClassName(hwnd).StartsWith(UiClassPrefix, StringComparison.Ordinal)) return true;
            GetWindowThreadProcessId(hwnd, out uint pid);
            string? version = UiVersionFromPath(ProcessPath(pid));
            if (version is null) { problem = "a window titled like PredatorSense belongs to another program"; return true; }
            if (version != VerifiedVersion) { problem = $"PredatorSense {version} is not the verified {VerifiedVersion}"; return true; }
            hit = hwnd;
            return false;
        }, IntPtr.Zero);
        return new Found(hit, hit == IntPtr.Zero ? problem ?? "PredatorSense window not open" : null);
    }

    /// <summary>PSAdminAgent's hidden window, verified by process path and file version. Needs admin to read the path.</summary>
    public static Found FindAgentWindow()
    {
        foreach (var process in Process.GetProcessesByName("PSAdminAgent"))
        {
            using (process)
            {
                string? path = ProcessPath((uint)process.Id);
                if (path is null) return new Found(IntPtr.Zero, "PSAdminAgent's path can't be read (not running as admin)");
                if (!string.Equals(path, AgentPath, StringComparison.OrdinalIgnoreCase)) continue;
                string? version = FileVersionInfo.GetVersionInfo(path).FileVersion;
                if (version != VerifiedVersion) return new Found(IntPtr.Zero, $"PSAdminAgent {version} is not the verified {VerifiedVersion}");

                // FindWindow misses this window; enumerating the agent's thread windows finds it.
                foreach (ProcessThread thread in process.Threads)
                {
                    IntPtr hit = IntPtr.Zero;
                    EnumThreadWindows((uint)thread.Id, (hwnd, _) =>
                    {
                        if (ClassName(hwnd) == AgentClass) { hit = hwnd; return false; }
                        return true;
                    }, IntPtr.Zero);
                    if (hit != IntPtr.Zero) return new Found(hit, null);
                }
                return new Found(IntPtr.Zero, "PSAdminAgent's window not found");
            }
        }
        return new Found(IntPtr.Zero, "PSAdminAgent not running");
    }

    static string WindowText(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        InternalGetWindowText(hwnd, sb, sb.Capacity); // sends no message to the window
        return sb.ToString();
    }

    static string? ProcessPath(uint pid)
    {
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageNameW(handle, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }
}
