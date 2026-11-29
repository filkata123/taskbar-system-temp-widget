namespace TaskbarWidget;

/// <summary>A small rolling log in C:\ProgramData\taskbar-system-temp-widget\. Never throws.</summary>
internal static class Log
{
    const long MaxBytes = 1_000_000;
    static readonly object Gate = new();
    static string? _path;

    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "taskbar-system-temp-widget");

    public static void Init()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            _path = Path.Combine(Directory, "widget.log");
        }
        catch { _path = null; }
    }

    public static void Info(string message)
    {
        lock (Gate)
        {
            if (_path is null) return;
            try
            {
                var file = new FileInfo(_path);
                if (file.Exists && file.Length > MaxBytes) File.Move(_path, _path + ".1", overwrite: true);
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}\r\n");
            }
            catch { /* logging must never break the Widget */ }
        }
    }
}
