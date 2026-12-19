namespace GHG.AntiCheat.Core.Models;

public sealed class GameInfo
{
    public bool Found { get; set; }
    public int Pid { get; set; }
    public string ProcessName { get; set; } = string.Empty;
    public string? ExecutablePath { get; set; }
    public string? InstallDirectory { get; set; }
    public string? FileVersion { get; set; }
    public string? ProductVersion { get; set; }
    public string? CompanyName { get; set; }
    public InstallationKind InstallationKind { get; set; } = InstallationKind.Unknown;
    public bool IsGsClient { get; set; }
    public string? SteamId64 { get; set; }
    public string? SteamAccountId { get; set; }
    public string? PlayerName { get; set; }
    public bool AccessDenied { get; set; }
    public DateTimeOffset DetectedAt { get; set; } = DateTimeOffset.Now;

    public string DisplayName => Found ? $"{ProcessName}.exe" : "No detectado";

    public string InstallationText => InstallationKind switch
    {
        InstallationKind.Steam => "Steam",
        InstallationKind.NoSteam => "No-Steam",
        _ => "Desconocida"
    };

    public string ShortPath => string.IsNullOrWhiteSpace(ExecutablePath)
        ? "Ruta no disponible"
        : ExecutablePath!;
}
