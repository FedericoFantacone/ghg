namespace GHG.AntiCheat.Core.Models;

public sealed class Finding
{
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public SecurityLevel Level { get; set; } = SecurityLevel.Warning;
    public string Detail { get; set; } = string.Empty;

    public Finding() { }

    public Finding(string code, string title, SecurityLevel level, string detail)
    {
        Code = code;
        Title = title;
        Level = level;
        Detail = detail;
    }
}

public sealed class SecurityAssessment
{
    public SecurityLevel Level { get; set; } = SecurityLevel.Clean;
    public int Score { get; set; } = 100;
    public string Summary { get; set; } = "Sin anomalías detectadas";
    public List<Finding> Findings { get; set; } = new();

    public string LevelText => Level switch
    {
        SecurityLevel.Clean => "CLEAN",
        SecurityLevel.Info => "INFO",
        SecurityLevel.Warning => "WARNING",
        SecurityLevel.Suspicious => "SUSPICIOUS",
        SecurityLevel.Detected => "DETECTED",
        _ => "CLEAN"
    };
}
