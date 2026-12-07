using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class GameDetector
{
    internal static readonly string[] GameProcessNames = { "hl", "cstrike", "cs", "counter-strike" };

    public GameInfo Detect()
    {
        foreach (var name in GameProcessNames)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        var path = NativeMethods.GetProcessPath(process.Id);
                        if (string.IsNullOrWhiteSpace(path))
                        {
                            try { path = process.MainModule?.FileName; } catch { /* access denied */ }
                        }

                        if (string.IsNullOrWhiteSpace(path) ||
                            !string.Equals(Path.GetFileName(path), $"{name}.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            // Continue: the process name may be a prefix of another process.
                            if (string.IsNullOrWhiteSpace(path)) continue;
                        }

                        return BuildGameInfo(process.Id, name, path);
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Warn("game", $"No se pudo inspeccionar el proceso {name}.exe (PID {process.Id})", ex);
                        return new GameInfo
                        {
                            Found = true,
                            Pid = process.Id,
                            ProcessName = name,
                            AccessDenied = true,
                            DetectedAt = DateTimeOffset.Now
                        };
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            finally
            {
                foreach (var process in processes) process.Dispose();
            }
        }

        return new GameInfo { Found = false, DetectedAt = DateTimeOffset.Now };
    }

    private static GameInfo BuildGameInfo(int pid, string processName, string executablePath)
    {
        var info = new GameInfo
        {
            Found = true,
            Pid = pid,
            ProcessName = processName,
            ExecutablePath = executablePath,
            DetectedAt = DateTimeOffset.Now
        };

        try
        {
            var versionInfo = FileVersionInfo.GetVersionInfo(executablePath);
            info.FileVersion = versionInfo.FileVersion;
            info.ProductVersion = versionInfo.ProductVersion;
            info.CompanyName = versionInfo.CompanyName;
        }
        catch
        {
            // Version metadata is optional.
        }

        info.InstallDirectory = ResolveInstallDirectory(executablePath);
        info.InstallationKind = DetectInstallation(executablePath);
        info.PlayerName = ReadPlayerName(info.InstallDirectory);

        if (info.InstallationKind == InstallationKind.Steam)
        {
            info.SteamAccountId = AppPaths.GetSteamAccountId();
            info.SteamId64 = AppPaths.ToSteamId64(info.SteamAccountId);
        }

        return info;
    }

    private static string? ReadPlayerName(string? installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory)) return null;

        foreach (var file in new[] { "config.cfg", "userconfig.cfg" })
        {
            var path = Path.Combine(installDirectory!, "cstrike", file);
            if (!File.Exists(path)) continue;

            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    var trimmed = line.Trim();
                    if (!trimmed.StartsWith("name ", StringComparison.OrdinalIgnoreCase)) continue;

                    var start = trimmed.IndexOf('"');
                    var end = trimmed.LastIndexOf('"');
                    if (start >= 0 && end > start)
                    {
                        var value = trimmed[(start + 1)..end].Trim();
                        if (!string.IsNullOrWhiteSpace(value)) return value;
                    }
                }
            }
            catch
            {
                // Optional value.
            }
        }

        return null;
    }

    private static string ResolveInstallDirectory(string executablePath)
    {
        var directory = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(directory)) return string.Empty;

        // Some No-Steam packs launch cstrike.exe from inside the cstrike folder.
        if (string.Equals(Path.GetFileName(directory), "cstrike", StringComparison.OrdinalIgnoreCase))
            return Directory.GetParent(directory)?.FullName ?? directory;

        return directory;
    }

    private static InstallationKind DetectInstallation(string executablePath)
    {
        try
        {
            var normalized = Path.GetFullPath(executablePath);
            var directory = Path.GetDirectoryName(normalized) ?? string.Empty;
            var installDirectory = ResolveInstallDirectory(normalized);

            if (normalized.Contains($"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                return InstallationKind.Steam;

            var steamRoot = AppPaths.GetSteamInstallPath();
            if (!string.IsNullOrWhiteSpace(steamRoot) &&
                normalized.StartsWith(Path.GetFullPath(steamRoot), StringComparison.OrdinalIgnoreCase))
                return InstallationKind.Steam;

            var steamMarkers = new[]
            {
                Path.Combine(installDirectory, "steam_api.dll"),
                Path.Combine(installDirectory, "steam_api64.dll"),
                Path.Combine(installDirectory, "steamclient.dll"),
                Path.Combine(installDirectory, "Steam.dll"),
                Path.Combine(installDirectory, "cstrike", "steam_appid.txt"),
                Path.Combine(directory, "steam_appid.txt")
            };

            if (steamMarkers.Any(File.Exists))
                return InstallationKind.Steam;

            // A non-Steam install is the safe default when the executable lives outside Steam.
            return InstallationKind.NoSteam;
        }
        catch
        {
            return InstallationKind.Unknown;
        }
    }
}
