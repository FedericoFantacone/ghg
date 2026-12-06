using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace GHG.AntiCheat.Core.Infrastructure;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GHGAntiCheat");

    public static string Logs => Path.Combine(Root, "logs");
    public static string Data => Path.Combine(Root, "data");
    public static string Cache => Path.Combine(Root, "cache");
    public static string Updates => Path.Combine(Root, "updates");
    public static string StateFile => Path.Combine(Data, "state.json");
    public static string BaselineFile => Path.Combine(Data, "baseline.json");
    public static string ReportQueueFile => Path.Combine(Data, "report-queue.json");
    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string LogFile => Path.Combine(Logs, "ghg-anticheat.log");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Cache);
        Directory.CreateDirectory(Updates);
    }

    public static string NativeDllPath(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "native", fileName),
            Path.Combine(AppContext.BaseDirectory, fileName),
            Path.Combine(AppContext.BaseDirectory, "..", "native", fileName),
            Path.Combine(Cache, "native", fileName)
        };

        return candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists)
               ?? candidates[0];
    }

    public static string GetMachineHash(string installId)
    {
        var machineGuid = string.Empty;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            machineGuid = key?.GetValue("MachineGuid") as string ?? string.Empty;
        }
        catch
        {
            // Non-critical: fall back to a per-install hash.
        }

        var source = string.IsNullOrWhiteSpace(machineGuid)
            ? $"{Environment.MachineName}|{installId}"
            : $"{machineGuid}|{installId}";

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(source));
        return Convert.ToHexString(hash)[..32].ToLowerInvariant();
    }

    public static string GetSteamAccountId()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess");
            var value = key?.GetValue("ActiveUser");
            if (value is int accountId && accountId > 0)
                return accountId.ToString();
        }
        catch
        {
            // Optional.
        }

        return string.Empty;
    }

    public static string ToSteamId64(string? accountId)
    {
        if (!uint.TryParse(accountId, out var id) || id == 0)
            return string.Empty;

        const ulong steamIdBase = 76561197960265728UL;
        return (steamIdBase + id).ToString();
    }

    public static string? GetSteamInstallPath()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            var path = key?.GetValue("SteamPath") as string;
            if (!string.IsNullOrWhiteSpace(path))
                return Path.GetFullPath(path);
        }
        catch
        {
            // Optional.
        }

        return null;
    }
}
