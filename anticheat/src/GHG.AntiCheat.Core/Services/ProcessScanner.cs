using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ProcessScanResult
{
    public List<ProcessSnapshot> Suspicious { get; } = new();
    public int TotalProcesses { get; set; }
}

public sealed class ProcessScanner
{
    private sealed record Rule(string Token, SecurityLevel Level, string Reason, bool Exact = false);

    private static readonly Rule[] Rules =
    {
        new("cheatengine", SecurityLevel.Suspicious, "Cheat Engine detectado"),
        new("cheat engine", SecurityLevel.Suspicious, "Cheat Engine detectado"),
        new("artmoney", SecurityLevel.Suspicious, "Herramienta de edición de memoria detectada"),
        new("x64dbg", SecurityLevel.Warning, "Depurador de procesos detectado"),
        new("x32dbg", SecurityLevel.Warning, "Depurador de procesos detectado"),
        new("ollydbg", SecurityLevel.Warning, "Depurador de procesos detectado"),
        new("windbg", SecurityLevel.Warning, "Depurador de procesos detectado"),
        new("ida64", SecurityLevel.Warning, "Herramienta de ingeniería inversa detectada"),
        new("ida", SecurityLevel.Warning, "Herramienta de ingeniería inversa detectada", Exact: true),
        new("dnspy", SecurityLevel.Warning, "Depurador de ensamblados detectado"),
        new("processhacker", SecurityLevel.Warning, "Herramienta de inspección de procesos detectada"),
        new("systeminformer", SecurityLevel.Warning, "Herramienta de inspección de procesos detectada"),
        new("procexp", SecurityLevel.Warning, "Herramienta de inspección de procesos detectada"),
        new("xenos", SecurityLevel.Suspicious, "Injector de DLL conocido detectado"),
        new("extremeinjector", SecurityLevel.Suspicious, "Injector de DLL conocido detectado"),
        new("ghinjector", SecurityLevel.Suspicious, "Injector de DLL conocido detectado"),
        new("dllinjector", SecurityLevel.Suspicious, "Injector de DLL conocido detectado"),
        new("injector", SecurityLevel.Warning, "Herramienta de inyección detectada"),
        new("sharpinjector", SecurityLevel.Suspicious, "Injector de DLL conocido detectado"),
        new("frida", SecurityLevel.Suspicious, "Framework de instrumentación dinámica detectado"),
        new("wallhack", SecurityLevel.Suspicious, "Herramienta asociada a wallhack"),
        new("aimbot", SecurityLevel.Suspicious, "Herramienta asociada a aimbot"),
        new("triggerbot", SecurityLevel.Suspicious, "Herramienta asociada a triggerbot"),
        new("multihack", SecurityLevel.Suspicious, "Multicheat detectado"),
        new("bhop", SecurityLevel.Warning, "Herramienta de bunnyhop detectada"),
        new("hlhack", SecurityLevel.Suspicious, "Cheat específico de Half-Life detectado"),
        new("cscheat", SecurityLevel.Suspicious, "Cheat específico de Counter-Strike detectado"),
        new("cs1.6cheat", SecurityLevel.Suspicious, "Cheat específico de Counter-Strike detectado"),
        new("hxd", SecurityLevel.Warning, "Editor hexadecimal detectado"),
        new("scylla", SecurityLevel.Warning, "Herramienta de dumping de procesos detectada"),
        new("lordpe", SecurityLevel.Warning, "Herramienta de edición de PE detectada"),
        new("sandboxie", SecurityLevel.Warning, "Entorno de aislamiento detectado"),
        new("obs64", SecurityLevel.Clean, "Overlay de grabación (permitido)")
    };

    public ProcessScanResult Scan()
    {
        var result = new ProcessScanResult();
        Process[] processes;

        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            AppLogger.Error("processes", "No se pudo enumerar los procesos", ex);
            return result;
        }

        result.TotalProcesses = processes.Length;
        var ownPid = Environment.ProcessId;

        foreach (var process in processes)
        {
            try
            {
                if (process.Id == ownPid) continue;

                var name = process.ProcessName;
                var rule = Match(name);
                if (rule is null) continue;

                var path = NativeMethods.GetProcessPath(process.Id);
                var snapshot = new ProcessSnapshot
                {
                    Pid = process.Id,
                    Name = name,
                    Path = path
                };

                try { snapshot.WorkingSetBytes = process.WorkingSet64; } catch { /* ignore */ }

                if (!string.IsNullOrWhiteSpace(path))
                {
                    try { snapshot.Company = FileVersionInfo.GetVersionInfo(path!).CompanyName; } catch { /* ignore */ }
                }

                // A cheat tool outside the usual tool folders is more relevant, but the
                // process itself never proves a modification of the game.
                if (rule.Level == SecurityLevel.Clean) continue;

                if (IsSuspiciousLocation(path) && rule.Level == SecurityLevel.Warning)
                    rule = rule with { Level = SecurityLevel.Suspicious };

                snapshot.Level = rule.Level;
                snapshot.Reason = rule.Reason;
                result.Suspicious.Add(snapshot);
            }
            catch
            {
                // Process exited or access denied: ignore.
            }
            finally
            {
                process.Dispose();
            }
        }

        return result;
    }

    private static Rule? Match(string processName)
    {
        var normalized = processName.Replace(" ", string.Empty).ToLowerInvariant();

        foreach (var rule in Rules)
        {
            var token = rule.Token.Replace(" ", string.Empty);
            if (rule.Exact ? normalized == token : normalized.Contains(token, StringComparison.Ordinal))
                return rule;
        }

        return null;
    }

    private static bool IsSuspiciousLocation(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;

        var lower = path.ToLowerInvariant();
        return lower.Contains(@"\temp\") || lower.Contains(@"\downloads\") ||
               lower.Contains(@"\desktop\") || lower.Contains(@"\appdata\local\temp\") ||
               lower.Contains(@"\users\public\");
    }
}
