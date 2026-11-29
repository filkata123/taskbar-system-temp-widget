using System.Globalization;
using System.Security.Principal;

namespace TaskbarWidget;

internal static class Program
{
    const string InstanceMutex = @"Local\taskbar-system-temp-widget";

    [STAThread]
    static int Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, InstanceMutex, out bool firstInstance);
        if (!firstInstance) return 0; // a second copy exits silently

        Log.Init();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Info($"Unhandled exception: {e.ExceptionObject}");
        bool elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        Log.Info($"Start, version {typeof(Program).Assembly.GetName().Version}, elevated {elevated}");

        int exitCode = new Controller(elevated).Run(RunFor(args));
        Log.Info("Stop");
        return exitCode;
    }

    /// <summary>Development aid: <c>--run-seconds N</c> exits after N seconds.</summary>
    static TimeSpan? RunFor(string[] args)
    {
        int i = Array.IndexOf(args, "--run-seconds");
        return i >= 0 && i + 1 < args.Length && double.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var s)
            ? TimeSpan.FromSeconds(s)
            : null;
    }
}
