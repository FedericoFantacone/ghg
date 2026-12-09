using System.Text.Json;
using System.Text.Json.Serialization;
using GHG.AntiCheat.Core.Infrastructure;

namespace GHG.AntiCheat.Core.Configuration;

public sealed class AppSettings
{
    public string ClientVersion { get; set; } = "1.0.0";
    public string BackendBaseUrl { get; set; } = "https://api.granhermanogaming.com";
    public string BackendApiKey { get; set; } = string.Empty;
    public string UpdateManifestUrl { get; set; } = "https://api.granhermanogaming.com/api/v1/version/latest";
    public string WebsiteUrl { get; set; } = "https://granhermanogaming.com";
    public string DiscordUrl { get; set; } = string.Empty;
    public int ScanIntervalSeconds { get; set; } = 20;
    public int DeepScanIntervalSeconds { get; set; } = 180;
    public int HeartbeatIntervalSeconds { get; set; } = 60;
    public bool ReportingEnabled { get; set; } = true;
    public bool InjectionEnabled { get; set; } = true;
    public bool AllowSteamInjection { get; set; } = false;
    public bool StartMinimized { get; set; } = false;
    public int MaxEvents { get; set; } = 150;
    public string NativeDllName { get; set; } = "GHGClient.dll";
    public bool ServerPluginIntegrationEnabled { get; set; } = true;
    public bool ProcessDetectionEnabled { get; set; } = true;
    public bool PcCheatScanEnabled { get; set; } = true;
    public int PcCheatScanIntervalMinutes { get; set; } = 30;
    public bool LaunchMonitorEnabled { get; set; } = false;
    public bool TerminateCheatProcesses { get; set; } = false;
    public string[] AllowedProcesses { get; set; } =
    {
        "hl", "hlds", "obs64", "obs32", "chrome", "msedge", "firefox", "discord",
        "steam", "steamwebhelper", "gameoverlayui", "GHG.AntiCheat", "explorer",
        "dwm", "csrss", "svchost", "conhost", "dllhost", "RuntimeBroker", "taskhostw",
        "sihost", "ctfmon", "SearchHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "TextInputHost", "SecurityHealthSystray", "OneDrive", "WmiPrvSE", "audiodg"
    };

    public static AppSettings Load()
    {
        var settings = new AppSettings();

        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            string? json = File.Exists(path) ? File.ReadAllText(path) : EmbeddedAssets.ReadText("appsettings.json");

            if (!string.IsNullOrWhiteSpace(json))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                    settings = loaded;
            }
        }
        catch
        {
            // Invalid or missing configuration falls back to safe defaults.
        }

        settings.ScanIntervalSeconds = Math.Clamp(settings.ScanIntervalSeconds, 5, 300);
        settings.DeepScanIntervalSeconds = Math.Clamp(settings.DeepScanIntervalSeconds, 30, 3600);
        settings.HeartbeatIntervalSeconds = Math.Clamp(settings.HeartbeatIntervalSeconds, 15, 600);
        settings.MaxEvents = Math.Clamp(settings.MaxEvents, 20, 1000);
        settings.PcCheatScanIntervalMinutes = Math.Clamp(settings.PcCheatScanIntervalMinutes, 5, 1440);

        if (string.IsNullOrWhiteSpace(settings.NativeDllName))
            settings.NativeDllName = "GHGClient.dll";

        return settings;
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };
}
