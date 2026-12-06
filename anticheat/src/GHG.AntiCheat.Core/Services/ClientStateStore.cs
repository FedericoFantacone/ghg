using System.Security.Cryptography;
using System.Text.Json;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;

namespace GHG.AntiCheat.Core.Services;

public sealed class ClientState
{
    public string InstallId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset? LastSeenAt { get; set; }
    public DateTimeOffset? LastReportAt { get; set; }
    public long TotalScans { get; set; }
    public long TotalReports { get; set; }
    public string? LastReportedStatus { get; set; }
}

public static class ClientStateStore
{
    private static readonly object Sync = new();

    public static ClientState Load()
    {
        lock (Sync)
        {
            try
            {
                if (File.Exists(AppPaths.StateFile))
                {
                    var json = File.ReadAllText(AppPaths.StateFile);
                    var state = JsonSerializer.Deserialize<ClientState>(json, AppSettings.JsonOptions);
                    if (state is not null && !string.IsNullOrWhiteSpace(state.InstallId))
                        return state;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("state", "No se pudo leer el estado local", ex);
            }

            var created = new ClientState
            {
                InstallId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
                CreatedAt = DateTimeOffset.Now
            };
            Save(created);
            return created;
        }
    }

    public static void Save(ClientState state)
    {
        lock (Sync)
        {
            try
            {
                AppPaths.EnsureCreated();
                state.LastSeenAt = DateTimeOffset.Now;
                var json = JsonSerializer.Serialize(state, AppSettings.JsonOptions);
                var temp = AppPaths.StateFile + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, AppPaths.StateFile, true);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("state", "No se pudo guardar el estado local", ex);
            }
        }
    }
}
