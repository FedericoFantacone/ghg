using System.Diagnostics;
using System.Runtime.InteropServices;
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

    /// <summary>
    /// Chequeo liviano para el vigilante: usa una sola instantánea de procesos
    /// (Toolhelp) y devuelve si hay un proceso del juego y su PID. No resuelve
    /// ruta, versión ni instalación; eso lo hace Detect() en el escaneo real.
    /// </summary>
    public static (bool Found, int Pid, string Name) DetectProcessFast()
    {
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(
            NativeMethods.TH32CS_SNAPPROCESS, 0);

        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
            return (false, 0, string.Empty);

        try
        {
            var entry = new NativeMethods.PROCESSENTRY32
            {
                dwSize = (uint)Marshal.SizeOf<NativeMethods.PROCESSENTRY32>()
            };

            if (!NativeMethods.Process32First(snapshot, ref entry))
                return (false, 0, string.Empty);

            var bestRank = int.MaxValue;
            var bestPid = 0;
            var bestName = string.Empty;

            do
            {
                var name = Path.GetFileNameWithoutExtension(entry.szExeFile);
                if (string.IsNullOrWhiteSpace(name)) continue;

                var rank = Array.FindIndex(
                    GameProcessNames,
                    candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));

                if (rank < 0 || rank >= bestRank) continue;

                bestRank = rank;
                bestPid = (int)entry.th32ProcessID;
                bestName = name;
            }
            while (NativeMethods.Process32Next(snapshot, ref entry));

            return bestPid > 0
                ? (true, bestPid, bestName)
                : (false, 0, string.Empty);
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }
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
        info.IsGsClient = IsGsClientInstall(info.InstallDirectory);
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

    /// <summary>
    /// GSClient 1.6 es un cliente No-Steam que conserva el hl.exe de Valve pero
    /// reemplaza el motor y el cliente por DLLs propias (AppCore/AppRun, client_s.dll,
    /// engine.dll, video.dll, etc.) y trae su propio actualizador.
    /// </summary>
    internal static bool IsGsClientInstall(string? installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory)) return false;

        try
        {
            var directory = installDirectory!;
            var appcore = Path.Combine(directory, "appcore.dll");
            var apprun = Path.Combine(directory, "apprun.dll");
            var clientS = Path.Combine(directory, "client_s.dll");
            var engine = Path.Combine(directory, "engine.dll");

            if (!File.Exists(appcore))
            {
                // Algunas variantes solo dejan AppRun en la raíz.
                return File.Exists(apprun) && HasGsClientVersionInfo(apprun);
            }

            if (HasGsClientVersionInfo(appcore)) return true;
            if (File.Exists(apprun) && HasGsClientVersionInfo(apprun)) return true;

            // Respaldo si el archivo perdió sus recursos de versión: la firma
            // de nombres que trae GSClient (appcore + apprun o client_s + engine).
            return File.Exists(apprun) || (File.Exists(clientS) && File.Exists(engine));
        }
        catch
        {
            return false;
        }
    }

    private static bool HasGsClientVersionInfo(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            var info = FileVersionInfo.GetVersionInfo(path);
            return (info.ProductName?.Contains("GSCLIENT", StringComparison.OrdinalIgnoreCase) == true) ||
                   (info.CompanyName?.Contains("GSCLIENT", StringComparison.OrdinalIgnoreCase) == true) ||
                   (info.FileDescription?.Contains("AppCore", StringComparison.OrdinalIgnoreCase) == true);
        }
        catch
        {
            return false;
        }
    }

    public static InstallationKind DetectInstallation(string executablePath)
    {
        try
        {
            var normalized = Path.GetFullPath(executablePath);

            if (normalized.Contains($"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                return InstallationKind.Steam;

            var steamRoot = AppPaths.GetSteamInstallPath();
            if (!string.IsNullOrWhiteSpace(steamRoot) &&
                normalized.StartsWith(Path.GetFullPath(steamRoot), StringComparison.OrdinalIgnoreCase))
                return InstallationKind.Steam;

            // La ruta manda: si el ejecutable no está dentro de Steam, es No-Steam.
            // Los packs No-Steam también traen steam_api.dll/steamclient.dll, así que
            // esos archivos no sirven como indicador.
            return InstallationKind.NoSteam;
        }
        catch
        {
            return InstallationKind.Unknown;
        }
    }
}
