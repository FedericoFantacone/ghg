using System.Text.Json.Serialization;

namespace GHG.AntiCheat.Core.Models;

public sealed class DetectionEvent
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.Now;
    public EventSeverity Severity { get; set; } = EventSeverity.Info;
    public string Category { get; set; } = "general";
    public string Message { get; set; } = string.Empty;
    public string? Detail { get; set; }

    [JsonIgnore]
    public string TimeText => Timestamp.LocalDateTime.ToString("HH:mm:ss");

    [JsonIgnore]
    public string DateText => Timestamp.LocalDateTime.ToString("dd/MM/yyyy HH:mm:ss");

    [JsonIgnore]
    public string SeverityText => Severity switch
    {
        EventSeverity.Info => "INFO",
        EventSeverity.Warning => "WARNING",
        EventSeverity.Suspicious => "SUSPICIOUS",
        EventSeverity.Critical => "CRITICAL",
        _ => "INFO"
    };

    public static DetectionEvent Info(string category, string message, string? detail = null) =>
        new() { Severity = EventSeverity.Info, Category = category, Message = message, Detail = detail };

    public static DetectionEvent Warning(string category, string message, string? detail = null) =>
        new() { Severity = EventSeverity.Warning, Category = category, Message = message, Detail = detail };

    public static DetectionEvent Suspicious(string category, string message, string? detail = null) =>
        new() { Severity = EventSeverity.Suspicious, Category = category, Message = message, Detail = detail };

    public static DetectionEvent Critical(string category, string message, string? detail = null) =>
        new() { Severity = EventSeverity.Critical, Category = category, Message = message, Detail = detail };
}
