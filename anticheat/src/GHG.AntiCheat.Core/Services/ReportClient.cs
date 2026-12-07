using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ReportSendResult
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public long LatencyMs { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class ReportClient : IDisposable
{
    private static readonly HttpClient HttpClient = new(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
    })
    {
        Timeout = TimeSpan.FromSeconds(12)
    };

    private readonly AppSettings _settings;
    private readonly ClientState _state;
    private readonly string _machineHash;
    private readonly object _queueLock = new();

    public ReportClient(AppSettings settings, ClientState state)
    {
        _settings = settings;
        _state = state;
        _machineHash = AppPaths.GetMachineHash(state.InstallId);
        HttpClient.DefaultRequestHeaders.UserAgent.Clear();
        HttpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("GHG-AntiCheat", settings.ClientVersion));
        HttpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (!string.IsNullOrWhiteSpace(settings.BackendApiKey))
            HttpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-GHG-Key", settings.BackendApiKey);
    }

    public bool IsEnabled => _settings.ReportingEnabled && TryBuildUri("api/v1/reports", out _);

    public async Task<ReportSendResult> SendReportAsync(ReportPayload report, CancellationToken token = default)
    {
        report.InstallId = _state.InstallId;
        report.MachineHash = _machineHash;
        report.ClientVersion = _settings.ClientVersion;

        if (!_settings.ReportingEnabled)
            return new ReportSendResult { Success = false, Message = "Reportes desactivados." };

        if (!TryBuildUri("api/v1/reports", out var uri))
            return new ReportSendResult { Success = false, Message = "Backend no configurado." };

        var result = await PostAsync(uri!, report, token);
        if (result.Success)
        {
            _state.TotalReports++;
            _state.LastReportAt = DateTimeOffset.Now;
            _state.LastReportedStatus = report.Security.Level;
            ClientStateStore.Save(_state);
        }
        else
        {
            EnqueueReport(report);
        }

        return result;
    }

    public async Task<ReportSendResult> SendHeartbeatAsync(HeartbeatPayload heartbeat, CancellationToken token = default)
    {
        heartbeat.InstallId = _state.InstallId;
        heartbeat.MachineHash = _machineHash;
        heartbeat.ClientVersion = _settings.ClientVersion;

        if (!_settings.ReportingEnabled)
            return new ReportSendResult { Success = false, Message = "Reportes desactivados." };

        if (!TryBuildUri("api/v1/heartbeat", out var uri))
            return new ReportSendResult { Success = false, Message = "Backend no configurado." };

        return await PostAsync(uri!, heartbeat, token);
    }

    public async Task FlushQueueAsync(CancellationToken token = default)
    {
        if (!_settings.ReportingEnabled || !TryBuildUri("api/v1/reports", out var uri)) return;

        List<QueuedReport> queue;
        lock (_queueLock)
        {
            queue = LoadQueue();
        }

        if (queue.Count == 0) return;

        var remaining = new List<QueuedReport>();
        var sent = 0;

        foreach (var item in queue.Take(10))
        {
            if (token.IsCancellationRequested) break;

            var result = await PostAsync(uri!, item.Payload, token);
            if (result.Success)
            {
                sent++;
                _state.TotalReports++;
                _state.LastReportAt = DateTimeOffset.Now;
            }
            else
            {
                remaining.Add(item);
            }
        }

        remaining.AddRange(queue.Skip(10));

        lock (_queueLock)
        {
            SaveQueue(remaining);
        }

        if (sent > 0)
        {
            ClientStateStore.Save(_state);
            AppLogger.Info("reports", $"Se enviaron {sent} reportes en cola");
        }
    }

    public int GetQueueCount()
    {
        lock (_queueLock)
        {
            return LoadQueue().Count;
        }
    }

    private async Task<ReportSendResult> PostAsync(Uri uri, object payload, CancellationToken token)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var json = JsonSerializer.Serialize(payload, AppSettings.JsonOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await HttpClient.PostAsync(uri, content, token);
            stopwatch.Stop();

            var body = await response.Content.ReadAsStringAsync(token);
            return new ReportSendResult
            {
                Success = response.IsSuccessStatusCode,
                StatusCode = (int)response.StatusCode,
                LatencyMs = stopwatch.ElapsedMilliseconds,
                Message = response.IsSuccessStatusCode
                    ? "Reporte enviado"
                    : $"Backend respondió {(int)response.StatusCode}: {Trim(body)}"
            };
        }
        catch (OperationCanceledException)
        {
            return new ReportSendResult { Success = false, LatencyMs = stopwatch.ElapsedMilliseconds, Message = "Tiempo de espera agotado." };
        }
        catch (Exception ex)
        {
            AppLogger.Warn("reports", "No se pudo contactar al backend", ex);
            return new ReportSendResult
            {
                Success = false,
                LatencyMs = stopwatch.ElapsedMilliseconds,
                Message = "Sin conexión con el backend."
            };
        }
    }

    public async Task<List<OnlineUser>?> GetOnlineUsersAsync(CancellationToken token = default)
    {
        if (!TryBuildUri("api/v1/online", out var uri)) return null;

        try
        {
            using var response = await HttpClient.GetAsync(uri, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            var payload = JsonSerializer.Deserialize<OnlineUsersResponse>(body, AppSettings.JsonOptions);
            return payload?.Users;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("reports", "No se pudo obtener la lista de usuarios online", ex);
            return null;
        }
    }

    private sealed class OnlineUsersResponse
    {
        public List<OnlineUser> Users { get; set; } = new();
        public int Count { get; set; }
    }

    private bool TryBuildUri(string relative, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(_settings.BackendBaseUrl)) return false;

        var baseUrl = _settings.BackendBaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate($"{baseUrl}/{relative.TrimStart('/')}", UriKind.Absolute, out var built))
            return false;

        if (built.Scheme != Uri.UriSchemeHttps && built.Scheme != Uri.UriSchemeHttp)
            return false;

        uri = built;
        return true;
    }

    private void EnqueueReport(ReportPayload report)
    {
        try
        {
            lock (_queueLock)
            {
                var queue = LoadQueue();
                queue.Add(new QueuedReport { QueuedAt = DateTimeOffset.Now, Payload = report });
                if (queue.Count > 25) queue.RemoveRange(0, queue.Count - 25);
                SaveQueue(queue);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("reports", "No se pudo guardar el reporte en cola", ex);
        }
    }

    private static List<QueuedReport> LoadQueue()
    {
        try
        {
            if (!File.Exists(AppPaths.ReportQueueFile)) return new List<QueuedReport>();
            var json = File.ReadAllText(AppPaths.ReportQueueFile);
            return JsonSerializer.Deserialize<List<QueuedReport>>(json, AppSettings.JsonOptions) ?? new List<QueuedReport>();
        }
        catch
        {
            return new List<QueuedReport>();
        }
    }

    private static void SaveQueue(List<QueuedReport> queue)
    {
        try
        {
            AppPaths.EnsureCreated();
            var json = JsonSerializer.Serialize(queue, AppSettings.JsonOptions);
            var temp = AppPaths.ReportQueueFile + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, AppPaths.ReportQueueFile, true);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("reports", "No se pudo guardar la cola de reportes", ex);
        }
    }

    private static string Trim(string value) =>
        string.IsNullOrWhiteSpace(value) ? "(sin detalle)" : value.Length > 160 ? value[..160] : value;

    public void Dispose()
    {
        // The HttpClient is shared and owned by the application lifetime.
    }

    private sealed class QueuedReport
    {
        public DateTimeOffset QueuedAt { get; set; }
        public ReportPayload Payload { get; set; } = new();
    }
}
