using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class MonitoringService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly ClientState _state;
    private readonly GameDetector _gameDetector = new();
    private readonly ProcessScanner _processScanner = new();
    private readonly ModuleInspector _moduleInspector = new();
    private readonly MemoryInspector _memoryInspector = new();
    private readonly DriverInspector _driverInspector = new();
    private readonly ConfigInspector _configInspector = new();
    public ServerBridgeService ServerBridge => _serverBridge;
    private readonly ServerBridgeService _serverBridge = new();
    private readonly LaunchMonitor _launchMonitor = new();
    private DriverScanResult? _driverResult;
    private List<Finding> _configFindings = new();
    private readonly PcCheatScanner _pcCheatScanner = new();
    private List<Finding> _pcCheatFindings = new();
    private DateTimeOffset _lastPcCheatScan = DateTimeOffset.MinValue;
    private bool _pcCheatScanRunning;
    private readonly FileIntegrityService _fileIntegrity = new();
    private readonly SecurityEngine _securityEngine = new();
    private readonly InjectionEngine _injectionEngine;
    private readonly ReportClient _reportClient;
    private readonly UpdateService _updateService;

    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private readonly SemaphoreSlim _reportLock = new(1, 1);
    private readonly object _eventLock = new();
    private readonly Queue<DetectionEvent> _history = new();
    private readonly HashSet<string> _activeFindingKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _recentMessages = new(StringComparer.OrdinalIgnoreCase);

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private ScanSnapshot _lastSnapshot = new();
    private MemoryScanResult? _memoryResult;
    private FileIntegrityResult? _integrityResult;
    private int _deepScanPid;
    private bool _forceDeepNext;
    private int _verificationBlockedPid;
    private DateTimeOffset _lastDeepScan = DateTimeOffset.MinValue;
    private DateTimeOffset _lastScan = DateTimeOffset.MinValue;
    private DateTimeOffset _lastGameWatch = DateTimeOffset.MinValue;
    private DateTimeOffset _lastGameChangeScan = DateTimeOffset.MinValue;
    private DateTimeOffset _lastVerificationCheck = DateTimeOffset.MinValue;
    private int _verificationPid;
    private DateTimeOffset _monitoringStartedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastHeartbeat = DateTimeOffset.MinValue;
    private DateTimeOffset _lastQueueFlush = DateTimeOffset.MinValue;
    private DateTimeOffset _lastUpdateCheck = DateTimeOffset.MinValue;
    private DateTimeOffset _lastReportAttempt = DateTimeOffset.MinValue;
    private string _lastReportedSignature = string.Empty;
    private bool _forceHeartbeat;
    private int _lastInjectionPid;
    private DateTimeOffset _lastInjectionAttempt = DateTimeOffset.MinValue;
    private BackendState _backendState = BackendState.Connecting;
    private long _backendLatency;
    private string _backendMessage = "Conectando…";
    private UpdateCheckResult? _updateResult;
    private long _scanCounter;
    private bool _disposed;

    public MonitoringService(AppSettings settings, ClientState state)
    {
        _settings = settings;
        _state = state;
        _injectionEngine = new InjectionEngine(_moduleInspector);
        _reportClient = new ReportClient(settings, state);
        _updateService = new UpdateService(settings);

        if (!settings.ReportingEnabled)
        {
            _backendState = BackendState.Disabled;
            _backendMessage = "Reportes desactivados";
        }
    }

    public event Action<ScanSnapshot>? SnapshotUpdated;
    public event Action<DetectionEvent>? EventLogged;
    public event Action<MonitorState>? StateChanged;
    public event Action<UpdateCheckResult>? UpdateChecked;

    public MonitorState State { get; private set; } = MonitorState.Stopped;
    public ScanSnapshot Snapshot => _lastSnapshot;
    public UpdateService Updater => _updateService;
    public AppSettings Settings => _settings;
    public string MachineHash => AppPaths.GetMachineHash(_state.InstallId);
    public bool IsRunning => _loopTask is { IsCompleted: false };
    public int PendingReports => _reportClient.GetQueueCount();

    public async Task PingBackendAsync()
    {
        if (_lastSnapshot.Timestamp == default)
            await ForceScanAsync(deep: false).ConfigureAwait(false);

        await SendHeartbeatAsync(CancellationToken.None).ConfigureAwait(false);
    }

    public void Start()
    {
        if (_disposed || IsRunning) return;

        _cts = new CancellationTokenSource();
        _monitoringStartedAt = DateTimeOffset.Now;
        SetState(MonitorState.Starting);

        if (_settings.ServerPluginIntegrationEnabled)
        {
            // Limpiar restos de un cierre forzado o corte de luz antes de armar.
            _serverBridge.RemoveVerificationFile();

            var initialGame = _gameDetector.Detect();
            if (initialGame.Found)
            {
                // Si el juego ya estaba abierto, la setinfo llega tarde: no se escribe.
                _verificationBlockedPid = initialGame.Pid;
            }
            else
            {
                _serverBridge.EnsureFromRemembered();
            }
        }

        EmitEvent(DetectionEvent.Info("monitor", "GHG AntiCheat inició el monitoreo"));
        _loopTask = Task.Run(() => LoopAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;

        try
        {
            _cts.Cancel();
            if (_loopTask is not null)
                await _loopTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected.
        }
        catch (Exception ex)
        {
            AppLogger.Warn("monitor", "Error al detener el monitoreo", ex);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _loopTask = null;
            SetState(MonitorState.Stopped);
            EmitEvent(DetectionEvent.Info("monitor", "Monitoreo detenido"));
        }
    }

    public async Task<ScanSnapshot> ForceScanAsync(bool deep = true)
    {
        await ScanAsync(forceDeep: deep, CancellationToken.None).ConfigureAwait(false);
        return _lastSnapshot;
    }

    public async Task<List<OnlineUser>?> FetchOnlineUsersAsync(CancellationToken token = default)
    {
        return await _reportClient.GetOnlineUsersAsync(token).ConfigureAwait(false);
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        var result = await _updateService.CheckAsync().ConfigureAwait(false);
        _updateResult = result;
        _lastUpdateCheck = DateTimeOffset.Now;

        if (result.UpdateAvailable && result.Manifest is not null)
        {
            EmitEvent(DetectionEvent.Info("update", $"Actualización disponible: v{result.Manifest.Version}",
                result.Manifest.Notes), dedupeMinutes: 30);
        }
        else
        {
            EmitEvent(DetectionEvent.Info("update", result.Message), dedupeMinutes: 60);
        }

        RefreshSnapshotMetadata();
        UpdateChecked?.Invoke(result);
        return result;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        SetState(MonitorState.Running);
        var scanInterval = TimeSpan.FromSeconds(_settings.ScanIntervalSeconds);
        var heartbeatInterval = TimeSpan.FromSeconds(_settings.HeartbeatIntervalSeconds);

        try
        {
            await ScanAsync(forceDeep: true, token).ConfigureAwait(false);
            await CheckForUpdatesAsync().ConfigureAwait(false);
            await SendHeartbeatAsync(token).ConfigureAwait(false);

            while (!token.IsCancellationRequested)
            {
                var now = DateTimeOffset.Now;

                // Sin juego abierto no hace falta escanear tan seguido. Con el
                // juego abierto se mantiene un chequeo liviano más frecuente.
                var idleInterval = TimeSpan.FromSeconds(
                    Math.Max(_settings.ScanIntervalSeconds * 2, 45));
                var effectiveInterval = _lastSnapshot.Game.Found ? scanInterval : idleInterval;

                if (now - _lastScan >= effectiveInterval)
                {
                    var deep = now - _lastDeepScan >= TimeSpan.FromSeconds(_settings.DeepScanIntervalSeconds);
                    await ScanAsync(deep, token).ConfigureAwait(false);
                }

                // Vigilante liviano: abre/cierra CS y reacciona en ~1 s sin
                // esperar al intervalo normal de escaneo.
                var watchNow = DateTimeOffset.Now;
                if (watchNow - _lastGameWatch >= TimeSpan.FromSeconds(1))
                {
                    _lastGameWatch = watchNow;

                    var fast = GameDetector.DetectProcessFast();
                    var lastGame = _lastSnapshot.Game;
                    var changed = fast.Found != lastGame.Found ||
                                  (fast.Found && lastGame.Found && fast.Pid != lastGame.Pid);

                    if (changed && watchNow - _lastGameChangeScan >= TimeSpan.FromSeconds(3))
                    {
                        _lastGameChangeScan = watchNow;

                        if (fast.Found)
                        {
                            _lastDeepScan = DateTimeOffset.MinValue;
                            _forceDeepNext = true;
                        }

                        await ScanAsync(forceDeep: fast.Found, token).ConfigureAwait(false);
                    }
                }

                if (_forceHeartbeat || now - _lastHeartbeat >= heartbeatInterval)
                {
                    _forceHeartbeat = false;
                    await SendHeartbeatAsync(token).ConfigureAwait(false);
                }

                if (DateTimeOffset.Now - _lastQueueFlush >= TimeSpan.FromMinutes(2))
                {
                    _lastQueueFlush = DateTimeOffset.Now;
                    await _reportClient.FlushQueueAsync(token).ConfigureAwait(false);
                }

                if (DateTimeOffset.Now - _lastUpdateCheck >= TimeSpan.FromHours(1))
                    await CheckForUpdatesAsync().ConfigureAwait(false);

                await Task.Delay(1000, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            AppLogger.Error("monitor", "El monitoreo se detuvo por un error", ex);
            EmitEvent(DetectionEvent.Critical("monitor", "Error interno del monitoreo", ex.Message));
            SetState(MonitorState.Faulted);
        }
    }

    private async Task ScanAsync(bool forceDeep, CancellationToken token)
    {
        if (!await _scanLock.WaitAsync(0, token).ConfigureAwait(false))
            return;

        try
        {
            var now = DateTimeOffset.Now;
            _lastScan = now;

            var game = _gameDetector.Detect();
            var previousGame = _lastSnapshot.Game;

            UpdatePcCheatScan(now, game.Found);

            if (_settings.ServerPluginIntegrationEnabled &&
                game.Found &&
                game.Pid != _verificationBlockedPid &&
                (game.Pid != _verificationPid ||
                 now - _lastVerificationCheck >= TimeSpan.FromMinutes(3)))
            {
                _serverBridge.EnsureVerificationFile(game);
                _verificationPid = game.Pid;
                _lastVerificationCheck = now;
            }

            if (game.Found && (!previousGame.Found || previousGame.Pid != game.Pid))
            {
                EmitEvent(DetectionEvent.Info("game",
                    $"Counter-Strike detectado: {game.ProcessName}.exe (PID {game.Pid})",
                    $"{(game.IsGsClient ? "No-Steam (GSClient 1.6)" : game.InstallationText)} · {game.ExecutablePath}"));
                _lastDeepScan = DateTimeOffset.MinValue;
                _lastInjectionPid = 0;
                _lastInjectionAttempt = DateTimeOffset.MinValue;
                _forceHeartbeat = true;
            }
            else if (!game.Found && previousGame.Found)
            {
                EmitEvent(DetectionEvent.Info("game", "Counter-Strike se cerró"));
                _verificationBlockedPid = 0;
                _verificationPid = 0;
                _forceHeartbeat = true;

                // Al cerrar el CS, dejar el anticheat en OFF: borrar la setinfo.
                if (_settings.ServerPluginIntegrationEnabled)
                    _serverBridge.RemoveVerificationFile();
            }

            var processResult = _processScanner.Scan();

            if (_settings.ProcessDetectionEnabled && _settings.TerminateCheatProcesses)
                TerminateCheatProcesses(processResult.Suspicious);

            var moduleResult = game.Found
                ? _moduleInspector.Scan(game)
                : new ModuleScanResult();

            var modulesReadyForDeep = !game.Found ||
                                      moduleResult.CouldNotReadModules ||
                                      moduleResult.Modules.Count >= 80;
            var deepDue = game.Found &&
                          modulesReadyForDeep &&
                          (forceDeep ||
                           _forceDeepNext ||
                           _deepScanPid != game.Pid ||
                           now - _lastDeepScan >= TimeSpan.FromSeconds(_settings.DeepScanIntervalSeconds));

            if (game.Found && deepDue)
            {
                _forceDeepNext = false;
                var allowBaseline = processResult.Suspicious.Count == 0 &&
                                    moduleResult.Findings.All(f => f.Level < SecurityLevel.Suspicious);
                _memoryResult = _memoryInspector.Scan(game, moduleResult.Modules);
                _integrityResult = _fileIntegrity.Scan(game, allowBaseline);
                _driverResult = _driverInspector.Scan();
                _configFindings = _configInspector.Scan(game);
                _deepScanPid = game.Pid;
                _lastDeepScan = now;

                if (_integrityResult.BaselineCreated)
                {
                    EmitEvent(DetectionEvent.Info("integrity", "Línea base de archivos creada",
                        "Se guardaron hashes SHA-256 de la instalación actual."), dedupeMinutes: 0);
                }
            }
            else if (!game.Found)
            {
                _memoryResult = null;
                _integrityResult = null;
                _driverResult = null;
                _configFindings = new List<Finding>();
                _deepScanPid = 0;
                _forceDeepNext = false;
            }

            var injection = EvaluateInjection(game, moduleResult.GhgModuleLoaded);

            if (injection.Attempted && injection.Success)
            {
                moduleResult = _moduleInspector.Scan(game);
                injection = new InjectionEvaluation
                {
                    State = InjectionState.Injected,
                    Detail = injection.Detail,
                    Attempted = true,
                    Success = true
                };
            }

            var findings = new List<Finding>();

            if (_settings.ProcessDetectionEnabled)
            foreach (var process in processResult.Suspicious)
            {
                findings.Add(new Finding(
                    $"PROC_{Sanitize(process.Name)}",
                    process.Reason,
                    process.Level,
                    $"{process.Name}.exe (PID {process.Pid}) · {process.Path ?? "ruta no disponible"}"));
            }

            findings.AddRange(moduleResult.Findings);

            if (game.Found && moduleResult.CouldNotReadModules)
            {
                findings.Add(new Finding(
                    "MODULE_ACCESS_DENIED",
                    "No se pudieron leer los módulos del juego",
                    SecurityLevel.Warning,
                    "Ejecutá GHG AntiCheat como administrador para inspeccionar DLLs y técnicas de inyección."));
            }

            if (_memoryResult is not null) findings.AddRange(_memoryResult.Findings);
            if (_integrityResult is not null) findings.AddRange(_integrityResult.Findings);
            if (_driverResult is not null) findings.AddRange(_driverResult.Findings);
            findings.AddRange(_configFindings);
            if (_settings.PcCheatScanEnabled) findings.AddRange(_pcCheatFindings);

            if (_settings.LaunchMonitorEnabled)
                findings.AddRange(_launchMonitor.Scan(game, _settings.AllowedProcesses));

            var assessment = _securityEngine.Evaluate(findings);

            // Si aparece un hallazgo nuevo, el próximo escaneo liviano se
            // convierte en profundo para confirmarlo lo antes posible.
            if (EmitFindingEvents(assessment) && game.Found)
                _forceDeepNext = true;

            var snapshot = new ScanSnapshot
            {
                Timestamp = now,
                Game = game,
                Assessment = assessment,
                SuspiciousProcesses = processResult.Suspicious,
                TotalProcessCount = processResult.TotalProcesses,
                Modules = moduleResult.Modules,
                ThreadCount = _memoryResult?.ThreadCount ?? 0,
                UnbackedThreadCount = _memoryResult?.ConfirmedUnbackedThreadCount ?? 0,
                PrivateExecutableRegions = _memoryResult?.PrivateExecutableRegions ?? 0,
                IntegrityCheckedFiles = _integrityResult?.CheckedFiles ?? 0,
                IntegrityFailures = _integrityResult?.Failures ?? 0,
                InjectionState = injection.State,
                InjectionDetail = injection.Detail,
                GhgModuleLoaded = moduleResult.GhgModuleLoaded,
                DeepScanCompleted = game.Found && _lastDeepScan == now,
                BackendState = _backendState,
                BackendLatencyMs = _backendLatency,
                BackendMessage = _backendMessage,
                LastReportAt = _state.LastReportAt,
                IsElevated = EnvironmentInfo.IsElevated(),
                UpdateAvailable = _updateResult?.UpdateAvailable == true,
                UpdateVersion = _updateResult?.Manifest?.Version,
                ScanCount = _scanCounter,
                PendingReports = _reportClient.GetQueueCount(),
                Events = RecentEvents()
            };

            _lastSnapshot = snapshot;

            _scanCounter++;
            if (_scanCounter % 5 == 0)
            {
                _state.TotalScans += 5;
                ClientStateStore.Save(_state);
            }

            SnapshotUpdated?.Invoke(snapshot);

            if (game.Found)
                QueueReportIfNeeded(snapshot);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLogger.Error("monitor", "Error durante el escaneo", ex);
            EmitEvent(DetectionEvent.Warning("monitor", "El escaneo encontró un error interno", ex.Message));
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private void UpdatePcCheatScan(DateTimeOffset now, bool gameFound)
    {
        if (!_settings.PcCheatScanEnabled || _pcCheatScanRunning)
            return;

        // El escaneo de archivos/prefetch/registro es pesado: se posterga
        // mientras haya una partida abierta y durante los primeros minutos
        // para no competir con el arranque del juego.
        if (gameFound) return;
        if (_monitoringStartedAt != DateTimeOffset.MinValue &&
            now - _monitoringStartedAt < TimeSpan.FromMinutes(2))
            return;

        var interval = TimeSpan.FromMinutes(_settings.PcCheatScanIntervalMinutes);
        if (_lastPcCheatScan != DateTimeOffset.MinValue && now - _lastPcCheatScan < interval)
            return;

        _pcCheatScanRunning = true;
        _lastPcCheatScan = now;
        var token = _cts?.Token ?? CancellationToken.None;

        _ = Task.Run(() =>
        {
            try
            {
                var result = _pcCheatScanner.ScanAll(token);
                _pcCheatFindings = result;
            }
            catch (OperationCanceledException)
            {
                // Cierre normal de la app.
            }
            catch (Exception ex)
            {
                AppLogger.Warn("pc-scan", "Error durante el escaneo del PC", ex);
            }
            finally
            {
                _pcCheatScanRunning = false;
            }
        }, token);
    }

    private void TerminateCheatProcesses(IEnumerable<ProcessSnapshot> suspicious)
    {
        foreach (var process in suspicious.Where(p => p.Level == SecurityLevel.Suspicious).ToList())
        {
            if (IsTrustedPublisher(process.Company)) continue;

            try
            {
                System.Diagnostics.Process.GetProcessById(process.Pid).Kill(entireProcessTree: true);
                EmitEvent(DetectionEvent.Critical("process",
                    $"Proceso cerrado: {process.Name}.exe",
                    $"PID {process.Pid} · {process.Reason}"));
            }
            catch (Exception ex)
            {
                AppLogger.Warn("process", $"No se pudo cerrar {process.Name}", ex);
            }
        }
    }

    private static bool IsTrustedPublisher(string? company) =>
        !string.IsNullOrWhiteSpace(company) &&
        (company.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ||
         company.Contains("Valve", StringComparison.OrdinalIgnoreCase));

    private InjectionEvaluation EvaluateInjection(GameInfo game, bool moduleLoaded)
    {
        if (!game.Found)
            return new InjectionEvaluation
            {
                State = InjectionState.WaitingForGame,
                Detail = "Esperando a hl.exe"
            };

        if (moduleLoaded)
            return new InjectionEvaluation
            {
                State = InjectionState.Injected,
                Detail = "GHGClient.dll activo en hl.exe"
            };

        if (!_settings.InjectionEnabled)
            return new InjectionEvaluation
            {
                State = InjectionState.ExternalOnly,
                Detail = "Inyección desactivada · monitoreo externo activo"
            };

        if (game.InstallationKind == InstallationKind.Steam && !_settings.AllowSteamInjection)
            return new InjectionEvaluation
            {
                State = InjectionState.ExternalOnly,
                Detail = "Steam/VAC · monitoreo externo (inyección bloqueada por seguridad)"
            };

        var now = DateTimeOffset.Now;
        if (_lastInjectionPid == game.Pid && now - _lastInjectionAttempt < TimeSpan.FromMinutes(5))
        {
            return new InjectionEvaluation
            {
                State = InjectionState.Failed,
                Detail = "La inyección falló recientemente. Reintento en unos minutos."
            };
        }

        var dll = NativeBootstrap.EnsureClientModule(_settings.NativeDllName)
                  ?? AppPaths.NativeDllPath(_settings.NativeDllName);
        if (!File.Exists(dll))
        {
            _lastInjectionPid = game.Pid;
            _lastInjectionAttempt = now;

            return new InjectionEvaluation
            {
                State = InjectionState.Failed,
                Detail = $"Falta el módulo {_settings.NativeDllName} en la instalación."
            };
        }

        _lastInjectionPid = game.Pid;
        _lastInjectionAttempt = now;

        var result = _injectionEngine.Inject(game, dll, _settings.AllowSteamInjection);
        EmitEvent(result.Success
            ? DetectionEvent.Info("injection", "Módulo inyectado en hl.exe", result.Message)
            : DetectionEvent.Warning("injection", "No se pudo inyectar el módulo", result.Message), dedupeMinutes: 2);

        return new InjectionEvaluation
        {
            State = result.Success ? InjectionState.Injected : InjectionState.Failed,
            Detail = result.Message,
            Attempted = true,
            Success = result.Success
        };
    }

    private async Task SendHeartbeatAsync(CancellationToken token)
    {
        _lastHeartbeat = DateTimeOffset.Now;

        if (!_settings.ReportingEnabled)
        {
            SetBackend(BackendState.Disabled, 0, "Reportes desactivados");
            return;
        }

        var heartbeat = new HeartbeatPayload
        {
            SteamId = _lastSnapshot.Game.SteamId64,
            PlayerName = _lastSnapshot.Game.PlayerName,
            Status = _lastSnapshot.Assessment.LevelText,
            Score = _lastSnapshot.Assessment.Score,
            GameFound = _lastSnapshot.Game.Found,
            GamePid = _lastSnapshot.Game.Pid,
            GameProcess = _lastSnapshot.Game.ProcessName,
            GamePath = _lastSnapshot.Game.ExecutablePath,
            Installation = _lastSnapshot.Game.InstallationText,
            GhgModuleLoaded = _lastSnapshot.GhgModuleLoaded,
            InjectionState = _lastSnapshot.InjectionState.ToString(),
            WindowsVersion = EnvironmentInfo.WindowsVersion,
            IsElevated = EnvironmentInfo.IsElevated()
        };

        var result = await _reportClient.SendHeartbeatAsync(heartbeat, token).ConfigureAwait(false);

        if (result.Success)
        {
            SetBackend(BackendState.Online, result.LatencyMs, "Conectado");
        }
        else if (result.StatusCode == 0 || result.StatusCode >= 400)
        {
            // 0 = sin red · 4xx/5xx = backend existe pero no configurado
            SetBackend(BackendState.Local, 0, "Modo local · backend no configurado");
        }
        else
        {
            SetBackend(BackendState.Error, 0, result.Message);
        }

        RefreshSnapshotMetadata();
    }

    private void QueueReportIfNeeded(ScanSnapshot snapshot)
    {
        var signature = $"{snapshot.Assessment.Level}|" +
                        string.Join(";", snapshot.Assessment.Findings
                            .OrderBy(f => f.Code)
                            .Select(f => $"{f.Code}:{f.Detail}"));

        var now = DateTimeOffset.Now;
        var changed = !string.Equals(signature, _lastReportedSignature, StringComparison.Ordinal);
        // Los cambios de estado se reportan al instante. Un CLEAN sin cambios
        // solo refresca cada 30 min para no gastar rows_written de D1.
        var due = _lastReportAttempt == DateTimeOffset.MinValue ||
                  now - _lastReportAttempt >= TimeSpan.FromMinutes(30);

        if (!changed && !due) return;

        _lastReportedSignature = signature;
        _lastReportAttempt = now;

        var payload = BuildReportPayload(snapshot);
        _ = Task.Run(() => SendReportWorkerAsync(payload));
    }

    private async Task SendReportWorkerAsync(ReportPayload payload)
    {
        if (!await _reportLock.WaitAsync(0).ConfigureAwait(false)) return;

        try
        {
            var result = await _reportClient.SendReportAsync(payload).ConfigureAwait(false);
            if (result.Success)
            {
                SetBackend(BackendState.Online, result.LatencyMs, "Reporte enviado");
                RefreshSnapshotMetadata();
            }
            else if (result.StatusCode == 0 || result.StatusCode >= 400)
            {
                SetBackend(BackendState.Local, 0, "Modo local · backend no configurado");
                RefreshSnapshotMetadata();
            }
            else
            {
                SetBackend(BackendState.Error, 0, result.Message);
                RefreshSnapshotMetadata();
            }
        }
        finally
        {
            _reportLock.Release();
        }
    }

    private ReportPayload BuildReportPayload(ScanSnapshot snapshot)
    {
        var suspiciousModules = snapshot.Modules
            .Where(m => m.Level > SecurityLevel.Clean)
            .Take(30)
            .Select(m => new ModulePayload
            {
                Name = m.Name,
                Path = m.FilePath,
                Level = m.Level.ToString(),
                IsSigned = m.IsSigned,
                Reason = m.Reason
            })
            .ToList();

        return new ReportPayload
        {
            ClientVersion = _settings.ClientVersion,
            SteamId = snapshot.Game.SteamId64,
            Player = new PlayerPayload
            {
                WindowsUser = EnvironmentInfo.WindowsUser,
                WindowsVersion = EnvironmentInfo.WindowsVersion,
                Architecture = EnvironmentInfo.Architecture,
                IsElevated = EnvironmentInfo.IsElevated()
            },
            Game = new GamePayload
            {
                Found = snapshot.Game.Found,
                Pid = snapshot.Game.Pid,
                Process = snapshot.Game.ProcessName,
                Path = snapshot.Game.ExecutablePath,
                InstallDirectory = snapshot.Game.InstallDirectory,
                Version = snapshot.Game.FileVersion,
                Company = snapshot.Game.CompanyName,
                Installation = snapshot.Game.InstallationText,
                SteamId64 = snapshot.Game.SteamId64,
                ModuleCount = snapshot.Modules.Count,
                GhgModuleLoaded = snapshot.GhgModuleLoaded,
                SuspiciousModules = suspiciousModules
            },
            Security = new SecurityPayload
            {
                Level = snapshot.Assessment.LevelText,
                Score = snapshot.Assessment.Score,
                Summary = snapshot.Assessment.Summary,
                Findings = snapshot.Assessment.Findings.Select(f => new FindingPayload
                {
                    Code = f.Code,
                    Title = f.Title,
                    Level = f.Level.ToString(),
                    Detail = f.Detail
                }).ToList()
            },
            Stats = new StatsPayload
            {
                TotalProcesses = snapshot.TotalProcessCount,
                SuspiciousProcesses = snapshot.SuspiciousProcesses.Count,
                Threads = snapshot.ThreadCount,
                UnbackedThreads = snapshot.UnbackedThreadCount,
                PrivateExecutableRegions = snapshot.PrivateExecutableRegions,
                IntegrityCheckedFiles = snapshot.IntegrityCheckedFiles,
                IntegrityFailures = snapshot.IntegrityFailures,
                DeepScanSeconds = _settings.DeepScanIntervalSeconds
            },
            Events = RecentEvents().Select(e => new EventPayload
            {
                Timestamp = e.Timestamp,
                Severity = e.SeverityText,
                Category = e.Category,
                Message = e.Message,
                Detail = e.Detail
            }).ToList()
        };
    }

    private bool EmitFindingEvents(SecurityAssessment assessment)
    {
        var currentKeys = new HashSet<string>(
            assessment.Findings
                .Where(f => f.Level > SecurityLevel.Clean)
                .Select(f => $"{f.Code}|{f.Detail}"),
            StringComparer.OrdinalIgnoreCase);

        var hasNewFinding = false;

        foreach (var finding in assessment.Findings.Where(f => f.Level > SecurityLevel.Clean))
        {
            var key = $"{finding.Code}|{finding.Detail}";
            if (_activeFindingKeys.Contains(key)) continue;

            hasNewFinding = true;

            EmitEvent(new DetectionEvent
            {
                Severity = finding.Level switch
                {
                    SecurityLevel.Detected => EventSeverity.Critical,
                    SecurityLevel.Suspicious => EventSeverity.Suspicious,
                    SecurityLevel.Warning => EventSeverity.Warning,
                    _ => EventSeverity.Info
                },
                Category = finding.Code,
                Message = finding.Title,
                Detail = finding.Detail
            });
        }

        _activeFindingKeys.Clear();
        foreach (var key in currentKeys) _activeFindingKeys.Add(key);

        return hasNewFinding;
    }

    private List<DetectionEvent> RecentEvents()
    {
        lock (_eventLock)
            return _history.TakeLast(30).ToList();
    }

    private void EmitEvent(DetectionEvent detectionEvent, int dedupeMinutes = 0)
    {
        lock (_eventLock)
        {
            if (dedupeMinutes > 0)
            {
                if (_recentMessages.TryGetValue(detectionEvent.Message, out var seen) &&
                    DateTimeOffset.Now - seen < TimeSpan.FromMinutes(dedupeMinutes))
                    return;

                _recentMessages[detectionEvent.Message] = DateTimeOffset.Now;
                if (_recentMessages.Count > 300)
                {
                    var cutoff = DateTimeOffset.Now.AddHours(-6);
                    foreach (var key in _recentMessages.Where(pair => pair.Value < cutoff).Select(pair => pair.Key).ToList())
                        _recentMessages.Remove(key);
                }
            }

            _history.Enqueue(detectionEvent);
            while (_history.Count > 200) _history.Dequeue();
        }

        var level = detectionEvent.Severity switch
        {
            EventSeverity.Critical => "DETECTED",
            EventSeverity.Suspicious => "SUSPICIOUS",
            EventSeverity.Warning => "WARNING",
            _ => "INFO"
        };
        var text = string.IsNullOrWhiteSpace(detectionEvent.Detail)
            ? detectionEvent.Message
            : $"{detectionEvent.Message} | {detectionEvent.Detail}";
        AppLogger.Write(level, detectionEvent.Category, text, null);

        try
        {
            EventLogged?.Invoke(detectionEvent);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("monitor", "No se pudo notificar un evento a la interfaz", ex);
        }
    }

    private void SetBackend(BackendState state, long latencyMs, string message)
    {
        var changed = state != _backendState;
        _backendState = state;
        _backendLatency = latencyMs;
        _backendMessage = message;

        if (changed)
        {
            EmitEvent(state switch
            {
                BackendState.Online => DetectionEvent.Info("backend", "Conectado al backend"),
                BackendState.Local => DetectionEvent.Info("backend", "Modo local activo", "Backend no configurado · el anticheat funciona sin reportes"),
                BackendState.Disabled => DetectionEvent.Info("backend", "Backend desactivado", message),
                _ => DetectionEvent.Warning("backend", "Sin conexión con el backend", message)
            }, dedupeMinutes: 1);
        }
    }

    private void RefreshSnapshotMetadata()
    {
        var snapshot = _lastSnapshot;
        snapshot.BackendState = _backendState;
        snapshot.BackendLatencyMs = _backendLatency;
        snapshot.BackendMessage = _backendMessage;
        snapshot.LastReportAt = _state.LastReportAt;
        snapshot.IsElevated = EnvironmentInfo.IsElevated();
        snapshot.UpdateAvailable = _updateResult?.UpdateAvailable == true;
        snapshot.UpdateVersion = _updateResult?.Manifest?.Version;

        try
        {
            SnapshotUpdated?.Invoke(snapshot);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("monitor", "No se pudo actualizar la interfaz", ex);
        }
    }

    private void SetState(MonitorState state)
    {
        State = state;
        try { StateChanged?.Invoke(state); } catch { /* UI may be shutting down. */ }
    }

    private static string Sanitize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Take(24).ToArray());

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_settings.ServerPluginIntegrationEnabled)
            _serverBridge.RemoveVerificationFile();
        _cts?.Cancel();
        _cts?.Dispose();
        _scanLock.Dispose();
        _reportLock.Dispose();
    }

    private sealed class InjectionEvaluation
    {
        public InjectionState State { get; set; }
        public string Detail { get; set; } = string.Empty;
        public bool Attempted { get; set; }
        public bool Success { get; set; }
    }
}
