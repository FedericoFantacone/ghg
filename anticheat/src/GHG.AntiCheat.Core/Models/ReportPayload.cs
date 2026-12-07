namespace GHG.AntiCheat.Core.Models;

public sealed class ReportPayload
{
    public int Schema { get; set; } = 1;
    public string ClientVersion { get; set; } = "1.0.0";
    public string InstallId { get; set; } = string.Empty;
    public string MachineHash { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public string? SteamId { get; set; }
    public PlayerPayload Player { get; set; } = new();
    public GamePayload Game { get; set; } = new();
    public SecurityPayload Security { get; set; } = new();
    public StatsPayload Stats { get; set; } = new();
    public List<EventPayload> Events { get; set; } = new();
}

public sealed class HeartbeatPayload
{
    public string ClientVersion { get; set; } = "1.0.0";
    public string InstallId { get; set; } = string.Empty;
    public string MachineHash { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public string? SteamId { get; set; }
    public string? PlayerName { get; set; }
    public string Status { get; set; } = "CLEAN";
    public int Score { get; set; } = 100;
    public bool GameFound { get; set; }
    public int GamePid { get; set; }
    public string? GameProcess { get; set; }
    public string? GamePath { get; set; }
    public string? Installation { get; set; }
    public bool GhgModuleLoaded { get; set; }
    public string? InjectionState { get; set; }
    public string? WindowsVersion { get; set; }
    public bool IsElevated { get; set; }
}

public sealed class PlayerPayload
{
    public string? WindowsUser { get; set; }
    public string? WindowsVersion { get; set; }
    public string? Architecture { get; set; }
    public bool IsElevated { get; set; }
}

public sealed class GamePayload
{
    public bool Found { get; set; }
    public int Pid { get; set; }
    public string? Process { get; set; }
    public string? Path { get; set; }
    public string? InstallDirectory { get; set; }
    public string? Version { get; set; }
    public string? Company { get; set; }
    public string Installation { get; set; } = "Unknown";
    public string? SteamId64 { get; set; }
    public int ModuleCount { get; set; }
    public bool GhgModuleLoaded { get; set; }
    public List<ModulePayload> SuspiciousModules { get; set; } = new();
}

public sealed class ModulePayload
{
    public string Name { get; set; } = string.Empty;
    public string? Path { get; set; }
    public string Level { get; set; } = "Clean";
    public bool IsSigned { get; set; }
    public string? Reason { get; set; }
}

public sealed class SecurityPayload
{
    public string Level { get; set; } = "Clean";
    public int Score { get; set; } = 100;
    public string Summary { get; set; } = string.Empty;
    public List<FindingPayload> Findings { get; set; } = new();
}

public sealed class FindingPayload
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Level { get; set; } = "Warning";
    public string Detail { get; set; } = string.Empty;
}

public sealed class StatsPayload
{
    public int TotalProcesses { get; set; }
    public int SuspiciousProcesses { get; set; }
    public int Threads { get; set; }
    public int UnbackedThreads { get; set; }
    public int PrivateExecutableRegions { get; set; }
    public int IntegrityCheckedFiles { get; set; }
    public int IntegrityFailures { get; set; }
    public int DeepScanSeconds { get; set; }
}

public sealed class EventPayload
{
    public DateTimeOffset Timestamp { get; set; }
    public string Severity { get; set; } = "Info";
    public string Category { get; set; } = "general";
    public string Message { get; set; } = string.Empty;
    public string? Detail { get; set; }
}
