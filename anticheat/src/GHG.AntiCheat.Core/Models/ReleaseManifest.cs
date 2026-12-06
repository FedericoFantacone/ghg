namespace GHG.AntiCheat.Core.Models;

public sealed class ReleaseManifest
{
    public string Version { get; set; } = "1.0.0";
    public string? Url { get; set; }
    public string? Sha256 { get; set; }
    public long Size { get; set; }
    public string? Notes { get; set; }
    public bool Mandatory { get; set; }
    public string? PublishedAt { get; set; }

    public string SizeText => Size <= 0
        ? "Ejecutable para Windows"
        : Size >= 1024 * 1024
            ? $"{Size / 1024.0 / 1024.0:0.0} MB"
            : $"{Size / 1024.0:0} KB";

    public bool IsNewerThan(string currentVersion)
    {
        static System.Version ParseVersion(string value) =>
            System.Version.TryParse(value.TrimStart('v', 'V').Split('-')[0], out var parsed)
                ? parsed
                : new System.Version(1, 0, 0);

        return ParseVersion(Version) > ParseVersion(currentVersion);
    }
}

public sealed class UpdateCheckResult
{
    public bool UpdateAvailable { get; set; }
    public ReleaseManifest? Manifest { get; set; }
    public string Message { get; set; } = string.Empty;
}
