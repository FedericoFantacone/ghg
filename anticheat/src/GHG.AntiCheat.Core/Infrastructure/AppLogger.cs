using System.Text;

namespace GHG.AntiCheat.Core.Infrastructure;

public static class AppLogger
{
    private static readonly object Sync = new();
    private static bool _initialized;

    public static event Action<string>? LineWritten;

    public static void Initialize()
    {
        if (_initialized) return;
        AppPaths.EnsureCreated();
        _initialized = true;
        Info("system", "GHG AntiCheat iniciado");
    }

    public static void Info(string category, string message) => Write("INFO", category, message, null);
    public static void Warn(string category, string message, Exception? ex = null) => Write("WARN", category, message, ex);
    public static void Error(string category, string message, Exception? ex = null) => Write("ERROR", category, message, ex);

    public static void Write(string level, string category, string message, Exception? ex)
    {
        try
        {
            AppPaths.EnsureCreated();
            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [{category}] {message}";
            if (ex is not null)
                line += $" | {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex}";

            lock (Sync)
            {
                RotateIfNeeded();
                File.AppendAllText(AppPaths.LogFile, line + Environment.NewLine, Encoding.UTF8);
            }

            LineWritten?.Invoke(line);
        }
        catch
        {
            // Logging must never crash the monitor.
        }
    }

    private static void RotateIfNeeded()
    {
        try
        {
            var info = new FileInfo(AppPaths.LogFile);
            if (!info.Exists || info.Length < 2 * 1024 * 1024) return;

            var backup = Path.Combine(AppPaths.Logs, "ghg-anticheat.old.log");
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(AppPaths.LogFile, backup);
        }
        catch
        {
            // Ignore rotation errors.
        }
    }
}
