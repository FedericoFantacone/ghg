namespace GHG.AntiCheat.Core.Models;

public sealed class OnlineUser
{
    public string Name { get; set; } = "Jugador";
    public string? SteamId { get; set; }
    public string Status { get; set; } = "CLEAN";
    public int Score { get; set; } = 100;
    public bool GameFound { get; set; }
    public string? Installation { get; set; }
    public string? ClientVersion { get; set; }
    public DateTimeOffset LastSeen { get; set; }

    public string GameText => GameFound ? "En partida" : "Sin CS";
    public string InstallationText => string.IsNullOrWhiteSpace(Installation) ? "-" : Installation!;
    public string VersionText
    {
        get
        {
            var version = ClientVersion?.Trim();
            if (string.IsNullOrWhiteSpace(version)) return "-";
            return version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version : $"v{version}";
        }
    }
    public string LastSeenText => LastSeen == default
        ? "—"
        : LastSeen.ToLocalTime().ToString("HH:mm:ss");
}
