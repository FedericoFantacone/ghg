using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class LaunchMonitor
{
    private readonly HashSet<int> _baseline = new();
    private readonly Dictionary<int, Finding> _flagged = new();
    private int _sessionPid;

    public List<Finding> Scan(GameInfo game, IEnumerable<string> allowed)
    {
        var findings = new List<Finding>();

        if (!game.Found)
        {
            _sessionPid = 0;
            _baseline.Clear();
            _flagged.Clear();
            return findings;
        }

        var allowedSet = new HashSet<string>(
            allowed.Select(a => a.Replace(".exe", string.Empty, StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("launches", "No se pudieron enumerar los procesos", ex);
            return findings;
        }

        try
        {
            var alive = new HashSet<int>(processes.Select(p => p.Id));

            if (_sessionPid != game.Pid)
            {
                _sessionPid = game.Pid;
                _baseline.Clear();
                _flagged.Clear();
                foreach (var pid in alive) _baseline.Add(pid);
                return findings;
            }

            foreach (var pid in _flagged.Keys.Where(pid => !alive.Contains(pid)).ToList())
                _flagged.Remove(pid);

            foreach (var process in processes)
            {
                try
                {
                    var pid = process.Id;
                    if (pid == Environment.ProcessId || _baseline.Contains(pid) || _flagged.ContainsKey(pid))
                        continue;

                    var name = process.ProcessName;
                    if (allowedSet.Contains(name)) continue;

                    var path = NativeMethods.GetProcessPath(pid);
                    var suspiciousLocation = IsSuspiciousLocation(path);
                    if (!suspiciousLocation && IsWindowsComponent(path)) continue;

                    var level = suspiciousLocation ? SecurityLevel.Suspicious : SecurityLevel.Warning;

                    _flagged[pid] = new Finding(
                        "LAUNCH_UNLISTED",
                        "App abierta durante la partida",
                        level,
                        $"{name}.exe (PID {pid}) · {path ?? "ruta no disponible"}");
                }
                catch
                {
                    // Process exited or access denied.
                }
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }

        findings.AddRange(_flagged.Values);
        return findings;
    }

    private static bool IsWindowsComponent(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return true;
        }

        try
        {
            var company = string.IsNullOrWhiteSpace(path)
                ? null
                : FileVersionInfo.GetVersionInfo(path).CompanyName;
            return company is not null && company.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSuspiciousLocation(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var lower = path.ToLowerInvariant();
        return lower.Contains(@"\temp\") || lower.Contains(@"\downloads\") ||
               lower.Contains(@"\desktop\") || lower.Contains(@"\users\public\");
    }
}
