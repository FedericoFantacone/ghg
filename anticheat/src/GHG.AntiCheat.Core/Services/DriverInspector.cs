using System.Runtime.InteropServices;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class DriverScanResult
{
    public int DriverCount { get; set; }
    public List<Finding> Findings { get; } = new();
}

public sealed class DriverInspector
{
    private const int SystemModuleInformation = 11;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);
    private const int ModuleEntrySize = 284;
    private const int NameOffset = 28;
    private const int OffsetToFileNameOffset = 26;

    private static readonly string[] CheatDriverFragments =
    {
        "cheat", "hack", "aimbot", "wallhack", "triggerbot", "multihack", "inject", "xenos"
    };

    private static readonly HashSet<string> IgnoredDriverNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "EasyAntiCheat.sys", "EasyAntiCheat_EOS.sys"
    };

    public static bool IsIgnoredDriverName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return IgnoredDriverNames.Contains(name.Trim());
    }

    public DriverScanResult Scan()
    {
        var result = new DriverScanResult();

        try
        {
            var names = ListDriverNames();
            result.DriverCount = names.Count;

            foreach (var name in names)
            {
                if (IsIgnoredDriverName(name)) continue;

                var token = CheatDriverFragments.FirstOrDefault(f =>
                    name.Contains(f, StringComparison.OrdinalIgnoreCase));

                if (token is null) continue;

                result.Findings.Add(new Finding(
                    "DRV_CHEAT_NAME",
                    "Driver con nombre asociado a cheats",
                    SecurityLevel.Suspicious,
                    $"{name} · coincide con \"{token}\"."));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("drivers", "No se pudieron listar los drivers", ex);
        }

        return result;
    }

    // NtQuerySystemInformation funciona desde un proceso x86 en Windows x64.
    // EnumDeviceDrivers no: devuelve direcciones de 64 bits truncadas.
    private static List<string> ListDriverNames()
    {
        var names = new List<string>();
        var size = 64 * 1024;
        IntPtr buffer = IntPtr.Zero;

        try
        {
            while (true)
            {
                buffer = Marshal.ReAllocHGlobal(buffer == IntPtr.Zero ? Marshal.AllocHGlobal(size) : buffer, new IntPtr(size));
                var status = NtQuerySystemInformation(SystemModuleInformation, buffer, size, out _);

                if (status == 0) break;
                if (status != StatusInfoLengthMismatch)
                {
                    AppLogger.Warn("drivers", $"NtQuerySystemInformation devolvió 0x{status:X8}");
                    return names;
                }

                size *= 2;
                if (size > 16 * 1024 * 1024) return names;
            }

            var count = Marshal.ReadInt32(buffer);
            for (var i = 0; i < count; i++)
            {
                var entry = buffer + 4 + i * ModuleEntrySize;
                var fullPath = Marshal.PtrToStringAnsi(entry + NameOffset) ?? string.Empty;
                var offset = Marshal.ReadInt16(entry + OffsetToFileNameOffset);

                var name = offset > 0 && offset < fullPath.Length
                    ? fullPath[offset..]
                    : Path.GetFileName(fullPath);

                if (!string.IsNullOrWhiteSpace(name))
                    names.Add(name);
            }
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }

        return names;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int systemInformationClass, IntPtr systemInformation, int systemInformationLength, out int returnLength);
}
