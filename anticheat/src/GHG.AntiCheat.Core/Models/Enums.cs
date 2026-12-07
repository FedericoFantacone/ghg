namespace GHG.AntiCheat.Core.Models;

public enum SecurityLevel
{
    Clean = 0,
    Info = 1,
    Warning = 2,
    Suspicious = 3,
    Detected = 4
}

public enum EventSeverity
{
    Info = 0,
    Warning = 1,
    Suspicious = 2,
    Critical = 3
}

public enum InstallationKind
{
    Unknown = 0,
    Steam = 1,
    NoSteam = 2
}

public enum InjectionState
{
    NotApplicable = 0,
    WaitingForGame = 1,
    Injected = 2,
    ExternalOnly = 3,
    Failed = 4
}

public enum MonitorState
{
    Stopped = 0,
    Starting = 1,
    Running = 2,
    Paused = 3,
    Faulted = 4
}

public enum BackendState
{
    Offline = 0,
    Connecting = 1,
    Online = 2,
    Error = 3,
    Disabled = 4,
    Local = 5
}
