namespace GHG.AntiCheat.Core.Models;

public sealed class ScanSnapshot
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public GameInfo Game { get; set; } = new();
    public SecurityAssessment Assessment { get; set; } = new();
    public List<ProcessSnapshot> SuspiciousProcesses { get; set; } = new();
    public int TotalProcessCount { get; set; }
    public List<ModuleSnapshot> Modules { get; set; } = new();
    public int ThreadCount { get; set; }
    public int UnbackedThreadCount { get; set; }
    public int PrivateExecutableRegions { get; set; }
    public int IntegrityCheckedFiles { get; set; }
    public int IntegrityFailures { get; set; }
    public InjectionState InjectionState { get; set; } = InjectionState.WaitingForGame;
    public string InjectionDetail { get; set; } = "Esperando a hl.exe";
    public bool GhgModuleLoaded { get; set; }
    public bool DeepScanCompleted { get; set; }
    public BackendState BackendState { get; set; } = BackendState.Offline;
    public long BackendLatencyMs { get; set; }
    public string BackendMessage { get; set; } = "Sin conexión";
    public DateTimeOffset? LastReportAt { get; set; }
    public bool IsElevated { get; set; }
    public bool UpdateAvailable { get; set; }
    public string? UpdateVersion { get; set; }
    public long ScanCount { get; set; }
    public int PendingReports { get; set; }
    public List<DetectionEvent> Events { get; set; } = new();

    public bool IsClean => Assessment.Level == SecurityLevel.Clean;

    public string GameText => Game.Found ? $"{Game.ProcessName}.exe" : "No detectado";
}
