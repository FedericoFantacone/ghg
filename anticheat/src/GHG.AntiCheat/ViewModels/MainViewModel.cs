using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;
using GHG.AntiCheat.Core.Services;

namespace GHG.AntiCheat.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private readonly ClientState _state;
    public readonly MonitoringService _monitor;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _uptimeTimer;
    private readonly DateTimeOffset _sessionStarted = DateTimeOffset.Now;

    private DateTimeOffset _startedAt = DateTimeOffset.Now;
    private bool _shuttingDown;
    private bool _initialized;
    private int _page;
    private ReleaseManifest? _latestManifest;
    private string _statusMessage = "Monitoreo en segundo plano";

    private SecurityLevel _securityLevel;
    private string _securityLevelText = "—";
    private string _assessmentLevelText = "—";
    private string _baseSecuritySummary = "Esperando el primer escaneo";
    private int _securityScore;
    private string _securitySummary = "Esperando el primer escaneo";
    private string _lastScanText = "—";
    private int _findingCount;
    private string _findingCountText = "0 hallazgos";

    private bool _gameFound;
    private string _gameProcessText = "CS 1.6 no abierto";
    private string _gamePidText = "—";
    private string _gameVersionText = "—";
    private string _gamePath = "—";
    private string _gameInstallDirectory = "—";
    private string _installationText = "Desconocida";
    private string _steamIdText = "—";
    private string _gameStatusText = "CS 1.6 CERRADO";
    private bool _isGameOnline;
    private string _onlineStatusText = "ESPERANDO CS 1.6";
    private string _playerNameText = "—";
    private bool _notificationVisible;
    private string _notificationText = string.Empty;
    private bool _wasGameOnline;
    private bool _wasBackendOnline;
    private bool _sessionEnded;
    private bool _wasNetworkAvailable;
    private string _onlineUsersStatus = "Todavía no cargaste la lista.";
    private string _onlineUsersCountText = "0";
    private DispatcherTimer? _notificationTimer;
    private DispatcherTimer? _networkTimer;

    private InjectionState _injectionState = InjectionState.WaitingForGame;
    private string _injectionStateText = "ESPERANDO CS 1.6";
    private string _injectionDetail = "Abrí Counter-Strike 1.6 para comenzar";

    private BackendState _backendState = BackendState.Connecting;
    private string _backendStateText = "Conectando";
    private string _backendMessage = "Conectando…";
    private string _backendLatencyText = "—";
    private string _lastReportText = "—";
    private string _pendingReportsText = "0 pendientes";

    private MonitorState _monitorState = MonitorState.Stopped;
    private string _monitorStateText = "Detenido";
    private string _monitorDetail = "Iniciando protección";
    private bool _isMonitoring;
    private string _monitoringButtonText = "Iniciar";

    private bool _isElevated;
    private bool _isBusy;
    private bool _isCheckingUpdates;
    private bool _isDownloading;
    private double _downloadProgress;

    private bool _updateAvailable;
    private bool _updateRequired;
    private string _updateVersionText = "—";
    private string _updateStatusText = "Buscando actualizaciones…";
    private string? _updateNotes;

    private string _scanCountText = "0";
    private string _eventCountText = "0";
    private string _moduleCountText = "0";
    private string _processCountText = "0 activos";
    private string _threadCountText = "0 hilos";
    private string _integrityText = "Sin analizar";
    private string _uptimeText = "00:00:00";

    public MainViewModel()
    {
        _settings = AppSettings.Load();
        _state = ClientStateStore.Load();
        _monitor = new MonitoringService(_settings, _state);
        _dispatcher = Application.Current.Dispatcher;

        WindowsUser = EnvironmentInfo.WindowsUser;
        ClientVersion = _settings.ClientVersion;
        VersionText = $"GHG AntiCheat v{ClientVersion}";
        MachineIdText = _monitor.MachineHash[..Math.Min(12, _monitor.MachineHash.Length)];
        InstallIdText = _state.InstallId[..Math.Min(8, _state.InstallId.Length)];

        ScanNowCommand = new AsyncRelayCommand(ScanNowAsync, () => !_isBusy);
        ToggleMonitoringCommand = new AsyncRelayCommand(ToggleMonitoringAsync);
        CheckUpdatesCommand = new AsyncRelayCommand(CheckUpdatesAsync, () => !_isCheckingUpdates && !_isDownloading);
        InstallUpdateCommand = new AsyncRelayCommand(InstallUpdateAsync, () => _latestManifest is not null && !_isDownloading);
        PingBackendCommand = new AsyncRelayCommand(PingBackendAsync);
        OpenLogsCommand = new RelayCommand(OpenLogs);
        OpenWebsiteCommand = new RelayCommand(OpenWebsite);
        OpenServersCommand = new RelayCommand(OpenServers);
        CopyDiagnosticsCommand = new RelayCommand(CopyDiagnostics);
        RestartElevatedCommand = new RelayCommand(RestartElevated, () => !_isElevated);
        NavigateCommand = new RelayCommand<string>(Navigate);
        RefreshOnlineUsersCommand = new AsyncRelayCommand(RefreshOnlineUsersAsync);

        _uptimeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _uptimeTimer.Tick += (_, _) => UpdateUptime();

        _notificationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer!.Stop();
            NotificationVisible = false;
        };

        _networkTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _networkTimer.Tick += (_, _) =>
        {
            bool available;
            try { available = NetworkInterface.GetIsNetworkAvailable(); }
            catch { available = false; }

            if (!_wasNetworkAvailable && available)
                ShowNotification("Conexión exitosa a la red", 6);

            _wasNetworkAvailable = available;
        };
        _networkTimer.Start();

        _monitor.SnapshotUpdated += OnSnapshotUpdated;
        _monitor.EventLogged += OnEventLogged;
        _monitor.StateChanged += OnStateChanged;
        _monitor.UpdateChecked += OnUpdateChecked;
    }

    public ObservableCollection<DetectionEvent> Events { get; } = new();
    public ObservableCollection<Finding> Findings { get; } = new();
    public ObservableCollection<ModuleSnapshot> SuspiciousModules { get; } = new();
    public ObservableCollection<OnlineUser> OnlineUsers { get; } = new();

    public string WindowsUser { get; }
    public string ClientVersion { get; }
    public string VersionText { get; }
    public string MachineIdText { get; }
    public string InstallIdText { get; }

    public ICommand ScanNowCommand { get; }
    public ICommand ToggleMonitoringCommand { get; }
    public ICommand CheckUpdatesCommand { get; }
    public ICommand InstallUpdateCommand { get; }
    public ICommand PingBackendCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand OpenWebsiteCommand { get; }
    public ICommand OpenServersCommand { get; }
    public ICommand CopyDiagnosticsCommand { get; }
    public ICommand RestartElevatedCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand RefreshOnlineUsersCommand { get; }

    public AppSettings Settings => _settings;
    public string DataPathText => AppPaths.Data;
    public string LogPathText => AppPaths.Logs;
    public string NativeDllText => _settings.NativeDllName;
    public string BackendUrlText => _settings.BackendBaseUrl;
    public string UpdateUrlText => _settings.UpdateManifestUrl;
    public string WebsiteUrlText => _settings.WebsiteUrl;
    public string ScanIntervalText => $"{_settings.ScanIntervalSeconds} s";
    public string DeepScanIntervalText => $"{_settings.DeepScanIntervalSeconds} s";
    public string HeartbeatIntervalText => $"{_settings.HeartbeatIntervalSeconds} s";
    public bool ReportingEnabled => _settings.ReportingEnabled;
    public bool InjectionEnabled => _settings.InjectionEnabled;
    public bool AllowSteamInjection => _settings.AllowSteamInjection;
    public string RangeText =>
        $"Escaneo cada {_settings.ScanIntervalSeconds}s · profundo cada {_settings.DeepScanIntervalSeconds}s · heartbeat cada {_settings.HeartbeatIntervalSeconds}s";

    public bool ShowDashboard => _page == 0;
    public bool ShowActivity => _page == 1;
    public bool ShowSettings => _page == 2;
    public bool ShowOnline => _page == 3;

    public string OnlineUsersStatus
    {
        get => _onlineUsersStatus;
        private set => SetProperty(ref _onlineUsersStatus, value);
    }

    public string OnlineUsersCountText
    {
        get => _onlineUsersCountText;
        private set => SetProperty(ref _onlineUsersCountText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsGameOnline
    {
        get => _isGameOnline;
        private set => SetProperty(ref _isGameOnline, value);
    }

    public string OnlineStatusText
    {
        get => _onlineStatusText;
        private set => SetProperty(ref _onlineStatusText, value);
    }

    public bool SessionEnded
    {
        get => _sessionEnded;
        private set => SetProperty(ref _sessionEnded, value);
    }

    public string PlayerNameText
    {
        get => _playerNameText;
        private set => SetProperty(ref _playerNameText, value);
    }

    public bool NotificationVisible
    {
        get => _notificationVisible;
        private set => SetProperty(ref _notificationVisible, value);
    }

    public string NotificationText
    {
        get => _notificationText;
        private set => SetProperty(ref _notificationText, value);
    }

    public event Action<string>? ToastRequested;
    public event Action<string, bool>? AlertRequested;
    public event Action? MinimizeRequested;

    private void ShowNotification(string text, int seconds = 7)
    {
        NotificationText = text;
        NotificationVisible = true;

        if (_notificationTimer is not null)
        {
            _notificationTimer.Stop();
            _notificationTimer.Interval = TimeSpan.FromSeconds(seconds);
            _notificationTimer.Start();
        }

        try { ToastRequested?.Invoke(text); } catch { /* best effort */ }
    }

    private void ShowAlert(string text, bool warning, int seconds = 12)
    {
        NotificationText = text;
        NotificationVisible = true;

        if (_notificationTimer is not null)
        {
            _notificationTimer.Stop();
            _notificationTimer.Interval = TimeSpan.FromSeconds(seconds);
            _notificationTimer.Start();
        }

        try { AlertRequested?.Invoke(text, warning); } catch { /* best effort */ }
    }

    public SecurityLevel SecurityLevel
    {
        get => _securityLevel;
        private set => SetProperty(ref _securityLevel, value);
    }

    public string SecurityLevelText
    {
        get => _securityLevelText;
        private set => SetProperty(ref _securityLevelText, value);
    }

    public int SecurityScore
    {
        get => _securityScore;
        private set => SetProperty(ref _securityScore, value);
    }

    public string SecuritySummary
    {
        get => _securitySummary;
        private set => SetProperty(ref _securitySummary, value);
    }

    public string LastScanText
    {
        get => _lastScanText;
        private set => SetProperty(ref _lastScanText, value);
    }

    public int FindingCount
    {
        get => _findingCount;
        private set => SetProperty(ref _findingCount, value);
    }

    public string FindingCountText
    {
        get => _findingCountText;
        private set => SetProperty(ref _findingCountText, value);
    }

    public bool GameFound
    {
        get => _gameFound;
        private set => SetProperty(ref _gameFound, value);
    }

    public string GameProcessText
    {
        get => _gameProcessText;
        private set => SetProperty(ref _gameProcessText, value);
    }

    public string GamePidText
    {
        get => _gamePidText;
        private set => SetProperty(ref _gamePidText, value);
    }

    public string GameVersionText
    {
        get => _gameVersionText;
        private set => SetProperty(ref _gameVersionText, value);
    }

    public string GamePath
    {
        get => _gamePath;
        private set => SetProperty(ref _gamePath, value);
    }

    public string GameInstallDirectory
    {
        get => _gameInstallDirectory;
        private set => SetProperty(ref _gameInstallDirectory, value);
    }

    public string InstallationText
    {
        get => _installationText;
        private set => SetProperty(ref _installationText, value);
    }

    public string SteamIdText
    {
        get => _steamIdText;
        private set => SetProperty(ref _steamIdText, value);
    }

    public string GameStatusText
    {
        get => _gameStatusText;
        private set => SetProperty(ref _gameStatusText, value);
    }

    public InjectionState InjectionState
    {
        get => _injectionState;
        private set => SetProperty(ref _injectionState, value);
    }

    public string InjectionStateText
    {
        get => _injectionStateText;
        private set => SetProperty(ref _injectionStateText, value);
    }

    public string InjectionDetail
    {
        get => _injectionDetail;
        private set => SetProperty(ref _injectionDetail, value);
    }

    public BackendState BackendState
    {
        get => _backendState;
        private set => SetProperty(ref _backendState, value);
    }

    public string BackendStateText
    {
        get => _backendStateText;
        private set => SetProperty(ref _backendStateText, value);
    }

    public string BackendMessage
    {
        get => _backendMessage;
        private set => SetProperty(ref _backendMessage, value);
    }

    public string BackendLatencyText
    {
        get => _backendLatencyText;
        private set => SetProperty(ref _backendLatencyText, value);
    }

    public string LastReportText
    {
        get => _lastReportText;
        private set => SetProperty(ref _lastReportText, value);
    }

    public string PendingReportsText
    {
        get => _pendingReportsText;
        private set => SetProperty(ref _pendingReportsText, value);
    }

    public MonitorState MonitorState
    {
        get => _monitorState;
        private set => SetProperty(ref _monitorState, value);
    }

    public string MonitorStateText
    {
        get => _monitorStateText;
        private set => SetProperty(ref _monitorStateText, value);
    }

    public string MonitorDetail
    {
        get => _monitorDetail;
        private set => SetProperty(ref _monitorDetail, value);
    }

    public bool IsMonitoring
    {
        get => _isMonitoring;
        private set => SetProperty(ref _isMonitoring, value);
    }

    public string MonitoringButtonText
    {
        get => _monitoringButtonText;
        private set => SetProperty(ref _monitoringButtonText, value);
    }

    public bool IsElevated
    {
        get => _isElevated;
        private set => SetProperty(ref _isElevated, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
                (ScanNowCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool IsCheckingUpdates
    {
        get => _isCheckingUpdates;
        private set
        {
            if (SetProperty(ref _isCheckingUpdates, value))
                (CheckUpdatesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool IsDownloading
    {
        get => _isDownloading;
        private set
        {
            if (SetProperty(ref _isDownloading, value))
            {
                (InstallUpdateCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                (CheckUpdatesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public double DownloadProgress
    {
        get => _downloadProgress;
        private set => SetProperty(ref _downloadProgress, value);
    }

    public bool UpdateAvailable
    {
        get => _updateAvailable;
        private set
        {
            if (SetProperty(ref _updateAvailable, value))
                (InstallUpdateCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public bool UpdateRequired
    {
        get => _updateRequired;
        private set => SetProperty(ref _updateRequired, value);
    }

    public string UpdateVersionText
    {
        get => _updateVersionText;
        private set => SetProperty(ref _updateVersionText, value);
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public string? UpdateNotes
    {
        get => _updateNotes;
        private set
        {
            if (SetProperty(ref _updateNotes, value))
                OnPropertyChanged(nameof(HasUpdateNotes));
        }
    }

    public bool HasUpdateNotes => !string.IsNullOrWhiteSpace(UpdateNotes);

    public string ScanCountText
    {
        get => _scanCountText;
        private set => SetProperty(ref _scanCountText, value);
    }

    public string EventCountText
    {
        get => _eventCountText;
        private set => SetProperty(ref _eventCountText, value);
    }

    public string ModuleCountText
    {
        get => _moduleCountText;
        private set => SetProperty(ref _moduleCountText, value);
    }

    public string ProcessCountText
    {
        get => _processCountText;
        private set => SetProperty(ref _processCountText, value);
    }

    public string ThreadCountText
    {
        get => _threadCountText;
        private set => SetProperty(ref _threadCountText, value);
    }

    public string IntegrityText
    {
        get => _integrityText;
        private set => SetProperty(ref _integrityText, value);
    }

    public string UptimeText
    {
        get => _uptimeText;
        private set => SetProperty(ref _uptimeText, value);
    }

    public bool HasFindings => Findings.Count > 0;
    public bool HasEvents => Events.Count > 0;
    public bool IsShuttingDown => _shuttingDown;

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _startedAt = DateTimeOffset.Now;
        SessionEnded = false;
        IsElevated = EnvironmentInfo.IsElevated();
        _monitor.Start();
        _uptimeTimer.Start();
        UpdateUptime();
        ApplyMonitorState(MonitorState.Starting);
    }

    public async Task ShutdownAsync()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;
        _uptimeTimer.Stop();
        _networkTimer?.Stop();
        await _monitor.StopAsync().ConfigureAwait(false);
        _monitor.Dispose();
    }

    public async Task ShutdownAndCloseGameAsync()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;
        _uptimeTimer.Stop();
        _networkTimer?.Stop();
        await _monitor.StopAsync().ConfigureAwait(false);
        await _monitor.ServerBridge.ShutdownAndCloseGameAsync();
        _monitor.Dispose();
    }

    private async Task ScanNowAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        StatusMessage = "Escaneando hl.exe y procesos…";

        try
        {
            await _monitor.ForceScanAsync(deep: true).ConfigureAwait(true);
            StatusMessage = "Escaneo completado";
        }
        catch (Exception ex)
        {
            AppLogger.Error("ui", "Error al forzar el escaneo", ex);
            StatusMessage = "El escaneo falló";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ToggleMonitoringAsync()
    {
        if (_monitor.IsRunning)
        {
            await _monitor.StopAsync().ConfigureAwait(true);
            _uptimeTimer.Stop();
            StatusMessage = "Monitoreo pausado";
        }
        else
        {
            _startedAt = DateTimeOffset.Now;
            _monitor.Start();
            _uptimeTimer.Start();
            StatusMessage = "Protección activa";
        }

        ApplyMonitorState(_monitor.State);
    }

    private async Task CheckUpdatesAsync()
    {
        if (IsCheckingUpdates) return;

        IsCheckingUpdates = true;
        UpdateStatusText = "Buscando actualizaciones…";

        try
        {
            var result = await _monitor.CheckForUpdatesAsync().ConfigureAwait(true);
            ApplyUpdateResult(result);
        }
        catch (Exception ex)
        {
            UpdateStatusText = "No se pudo comprobar la versión";
            AppLogger.Warn("ui", "Error al buscar actualizaciones", ex);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_latestManifest is null || IsDownloading) return;

        var manifest = _latestManifest;
        var confirmation = MessageBox.Show(
            $"Se descargará GHG AntiCheat v{manifest.Version} desde el servidor oficial.\n\n" +
            "El instalador se verificará con SHA-256 antes de ejecutarse. La aplicación se reiniciará.\n\n" +
            "¿Continuar?",
            "Actualizar GHG AntiCheat",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes) return;

        IsDownloading = true;
        DownloadProgress = 0;
        UpdateStatusText = "Descargando actualización…";

        try
        {
            var progress = new Progress<double>(value => DownloadProgress = Math.Round(value * 100, 1));
            var downloaded = await _monitor.Updater.DownloadAsync(manifest, progress).ConfigureAwait(true);

            UpdateStatusText = "Actualización verificada. Reiniciando…";

            if (_monitor.Updater.LaunchUpdater(downloaded))
            {
                MessageBox.Show(
                    "La actualización se aplicará ahora. GHG AntiCheat se reiniciará automáticamente.",
                    "Actualización lista",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                _shuttingDown = true;
                Application.Current.Shutdown();
            }
            else
            {
                UpdateStatusText = "No se pudo iniciar el actualizador";
                MessageBox.Show(
                    "No se pudo iniciar el actualizador. El instalador quedó guardado en:\n" +
                    AppPaths.Updates,
                    "GHG AntiCheat",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = "La actualización falló";
            AppLogger.Error("ui", "Error al instalar la actualización", ex);
            MessageBox.Show(
                $"No se pudo actualizar GHG AntiCheat.\n\n{ex.Message}",
                "GHG AntiCheat",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private async Task PingBackendAsync()
    {
        StatusMessage = "Probando conexión con el backend…";

        try
        {
            await _monitor.PingBackendAsync().ConfigureAwait(true);
            StatusMessage = "Heartbeat enviado";
        }
        catch (Exception ex)
        {
            StatusMessage = "No se pudo contactar al backend";
            AppLogger.Warn("ui", "Error al probar el backend", ex);
        }
    }

    private void Navigate(string? page)
    {
        var target = page switch
        {
            "activity" => 1,
            "settings" => 2,
            "online" => 3,
            _ => 0
        };

        if (target == _page) return;
        _page = target;
        OnPropertyChanged(nameof(ShowDashboard));
        OnPropertyChanged(nameof(ShowActivity));
        OnPropertyChanged(nameof(ShowSettings));
        OnPropertyChanged(nameof(ShowOnline));

        if (target == 3)
            _ = RefreshOnlineUsersAsync();
    }

    private async Task RefreshOnlineUsersAsync()
    {
        if (_shuttingDown) return;

        OnlineUsersStatus = "Cargando usuarios online…";

        List<OnlineUser>? users;
        try
        {
            users = await _monitor.FetchOnlineUsersAsync();
        }
        catch
        {
            users = null;
        }

        if (users is null)
        {
            OnlineUsers.Clear();

            if (!IsGameOnline)
            {
                OnlineUsersCountText = "0";
                OnlineUsersStatus = "No hay usuarios online ahora. Abrí Counter-Strike para aparecer.";
                return;
            }

            var localName = !string.IsNullOrWhiteSpace(PlayerNameText) && PlayerNameText != "—"
                ? PlayerNameText
                : WindowsUser;

            OnlineUsers.Add(new OnlineUser
            {
                Name = localName,
                Status = SecurityLevelText,
                Score = SecurityScore,
                GameFound = true,
                Installation = InstallationText,
                ClientVersion = ClientVersion,
                LastSeen = DateTimeOffset.Now
            });

            OnlineUsersCountText = "1";
            OnlineUsersStatus = "Modo local · solo tu sesión (backend no disponible).";
            return;
        }

        OnlineUsers.Clear();
        foreach (var user in users.OrderByDescending(u => u.GameFound).ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase))
            OnlineUsers.Add(user);

        if (IsGameOnline && !string.IsNullOrWhiteSpace(PlayerNameText) && PlayerNameText != "—" &&
            !OnlineUsers.Any(u => string.Equals(u.Name, PlayerNameText, StringComparison.OrdinalIgnoreCase)))
        {
            OnlineUsers.Insert(0, new OnlineUser
            {
                Name = PlayerNameText,
                Status = SecurityLevelText,
                Score = SecurityScore,
                GameFound = true,
                Installation = InstallationText,
                ClientVersion = ClientVersion,
                LastSeen = DateTimeOffset.Now
            });
            users = users.Append(OnlineUsers[0]).ToList();
        }

        OnlineUsersCountText = users.Count.ToString();
        OnlineUsersStatus = users.Count == 0
            ? "No hay usuarios online ahora."
            : $"{users.Count} usuario{(users.Count == 1 ? "" : "s")} online";
    }

    private void OpenLogs()
    {
        try
        {
            AppPaths.EnsureCreated();
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.Logs,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo abrir la carpeta de logs", ex);
        }
    }

    private void OpenWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _settings.WebsiteUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo abrir el sitio web", ex);
        }
    }

    private void OpenServers()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"{_settings.WebsiteUrl.TrimEnd('/')}#servidores",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo abrir los servidores", ex);
        }
    }

    private void CopyDiagnostics()
    {
        try
        {
            var lines = new List<string>
            {
                $"GHG AntiCheat v{ClientVersion}",
                $"Estado: {SecurityLevelText} ({SecurityScore}/100) · {SecuritySummary}",
                $"Counter-Strike: {GameProcessText} {GamePidText} · {InstallationText}",
                $"Ruta: {GamePath}",
                $"Inyección: {InjectionStateText} · {InjectionDetail}",
                $"Backend: {BackendStateText} · {BackendMessage}",
                $"Máquina: {MachineIdText} · Instalación: {InstallIdText}",
                "",
                "Últimos eventos:"
            };

            foreach (var item in Events.Take(12))
                lines.Add($"[{item.TimeText}] {item.SeverityText} · {item.Message}");

            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            StatusMessage = "Diagnóstico copiado al portapapeles";
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo copiar el diagnóstico", ex);
        }
    }

    private void RestartElevated()
    {
        if (IsElevated) return;

        var confirmation = MessageBox.Show(
            "Reiniciar GHG AntiCheat como administrador permite inyectar el módulo en hl.exe " +
            "y revisar procesos protegidos.\n\n¿Continuar?",
            "Ejecutar como administrador",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes) return;

        try
        {
            var executable = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable)) return;

            Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = true,
                Verb = "runas"
            });

            _shuttingDown = true;
            Application.Current.Shutdown();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            StatusMessage = "Elevación cancelada";
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo reiniciar como administrador", ex);
            StatusMessage = "No se pudo elevar permisos";
        }
    }

    private void OnSnapshotUpdated(ScanSnapshot snapshot)
    {
        if (_shuttingDown) return;

        try
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ApplySnapshot(snapshot)));
        }
        catch
        {
            // Application is shutting down.
        }
    }

    private void OnEventLogged(DetectionEvent detectionEvent)
    {
        if (_shuttingDown) return;

        try
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                Events.Insert(0, detectionEvent);
                while (Events.Count > 120) Events.RemoveAt(Events.Count - 1);
                EventCountText = Events.Count.ToString();
                OnPropertyChanged(nameof(HasEvents));
            }));
        }
        catch
        {
            // Application is shutting down.
        }
    }

    private void OnStateChanged(MonitorState state)
    {
        if (_shuttingDown) return;

        try
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ApplyMonitorState(state)));
        }
        catch
        {
            // Application is shutting down.
        }
    }

    private void OnUpdateChecked(UpdateCheckResult result)
    {
        if (_shuttingDown) return;

        try
        {
            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ApplyUpdateResult(result)));
        }
        catch
        {
            // Application is shutting down.
        }
    }

    private void ApplySnapshot(ScanSnapshot snapshot)
    {
        SecurityLevel = snapshot.Assessment.Level;
        _assessmentLevelText = snapshot.Assessment.LevelText;
        _baseSecuritySummary = snapshot.Assessment.Summary;
        SecurityLevelText = snapshot.Assessment.LevelText;
        SecurityScore = snapshot.Assessment.Score;
        SecuritySummary = snapshot.Assessment.Summary;
        LastScanText = snapshot.Timestamp.ToLocalTime().ToString("HH:mm:ss");
        var detectedFindings = snapshot.Assessment.Findings
            .Where(f => f.Level == SecurityLevel.Detected)
            .ToList();
        FindingCount = detectedFindings.Count;
        FindingCountText = FindingCount == 1 ? "1 hallazgo" : $"{FindingCount} hallazgos";

        Findings.Clear();
        foreach (var finding in detectedFindings.Take(8)) Findings.Add(finding);
        OnPropertyChanged(nameof(HasFindings));

        SuspiciousModules.Clear();
        foreach (var module in snapshot.Modules.Where(m => m.Level == SecurityLevel.Detected).Take(8))
            SuspiciousModules.Add(module);

        GameFound = snapshot.Game.Found;
        GameStatusText = snapshot.Game.Found ? "CS 1.6 ABIERTO" : "CS 1.6 CERRADO";

        var wasGameOnline = _wasGameOnline;
        IsGameOnline = snapshot.Game.Found;

        if (wasGameOnline && !IsGameOnline && !SessionEnded)
        {
            SessionEnded = true;
            ShowAlert(
                "Se cerró CS 1.6. La sesión de protección terminó. Cerrá y volvé a abrir GHG AntiCheat para protegerte de nuevo.",
                true,
                20);
        }

        OnlineStatusText = SessionEnded
            ? "REINICIAR ANTICHEAT"
            : IsGameOnline ? "ONLINE" : "ESPERANDO CS 1.6";

        PlayerNameText = snapshot.Game.Found
            ? (string.IsNullOrWhiteSpace(snapshot.Game.PlayerName) ? "—" : snapshot.Game.PlayerName!)
            : string.Empty;

        if (!wasGameOnline && IsGameOnline && !SessionEnded)
        {
            var who = PlayerNameText == "—" ? string.Empty : $" · {PlayerNameText}";
            ShowAlert($"GHG AntiCheat ON{who}", false, 10);
            MinimizeRequested?.Invoke();
        }

        _wasGameOnline = IsGameOnline;
        GameProcessText = snapshot.Game.Found ? $"{snapshot.Game.ProcessName}.exe" : "CS 1.6 no abierto";
        GamePidText = snapshot.Game.Found ? snapshot.Game.Pid.ToString() : "—";
        GameVersionText = string.IsNullOrWhiteSpace(snapshot.Game.FileVersion) ? "—" : snapshot.Game.FileVersion!;
        GamePath = string.IsNullOrWhiteSpace(snapshot.Game.ExecutablePath) ? "—" : snapshot.Game.ExecutablePath!;
        GameInstallDirectory = string.IsNullOrWhiteSpace(snapshot.Game.InstallDirectory)
            ? "—"
            : snapshot.Game.InstallDirectory!;
        InstallationText = snapshot.Game.InstallationText;
        SteamIdText = string.IsNullOrWhiteSpace(snapshot.Game.SteamId64) ? "—" : snapshot.Game.SteamId64!;

        InjectionState = snapshot.InjectionState;
        InjectionStateText = snapshot.InjectionState switch
        {
            InjectionState.Injected => "INYECTADO",
            InjectionState.ExternalOnly => "EXTERNO",
            InjectionState.Failed => "FALLÓ",
            InjectionState.WaitingForGame => "ESPERANDO CS 1.6",
            _ => "N/A"
        };
        InjectionDetail = snapshot.InjectionDetail;

        BackendState = snapshot.BackendState;
        BackendStateText = snapshot.BackendState switch
        {
            BackendState.Online => "Online",
            BackendState.Connecting => "Conectando",
            BackendState.Error => "Error",
            BackendState.Disabled => "Desactivado",
            BackendState.Local => "Modo local",
            _ => "Sin conexión"
        };
        BackendMessage = snapshot.BackendMessage;
        BackendLatencyText = "—";

        var wasBackendOnline = _wasBackendOnline;
        var backendOnline = snapshot.BackendState == BackendState.Online;
        if (!wasBackendOnline && backendOnline)
            ShowNotification("Conexión exitosa con el servidor GHG", 6);

        _wasBackendOnline = backendOnline;
        LastReportText = snapshot.LastReportAt?.LocalDateTime.ToString("HH:mm:ss") ?? "—";
        PendingReportsText = snapshot.PendingReports == 0 ? "0 pendientes" : $"{snapshot.PendingReports} pendientes";

        ScanCountText = snapshot.ScanCount.ToString("N0");
        ModuleCountText = snapshot.Modules.Count.ToString();
        ProcessCountText = $"{snapshot.TotalProcessCount} activos";
        ThreadCountText = snapshot.ThreadCount > 0
            ? $"{snapshot.ThreadCount} hilos · {snapshot.UnbackedThreadCount} sin respaldo"
            : "Sin datos";
        IntegrityText = snapshot.IntegrityCheckedFiles > 0
            ? $"{snapshot.IntegrityCheckedFiles} archivos · {snapshot.IntegrityFailures} fallos"
            : "Sin analizar";

        IsElevated = snapshot.IsElevated;
        (RestartElevatedCommand as RelayCommand)?.RaiseCanExecuteChanged();
        ApplyMonitorState(_monitor.State);

        if (snapshot.UpdateAvailable && !string.IsNullOrWhiteSpace(snapshot.UpdateVersion))
        {
            UpdateAvailable = true;
            UpdateVersionText = $"v{snapshot.UpdateVersion}";
            UpdateStatusText = $"Nueva versión v{snapshot.UpdateVersion} disponible";
        }

        UpdateSecurityPresentation();

        if (snapshot.Timestamp == default)
            StatusMessage = "Esperando datos del motor de escaneo";
    }

    private void UpdateSecurityPresentation()
    {
        if (SessionEnded)
        {
            UpdateRequired = false;
            SecuritySummary = "Sesión finalizada · reiniciá el anticheat";
            return;
        }

        var updateRequired = UpdateAvailable && SecurityLevel == SecurityLevel.Clean;
        UpdateRequired = updateRequired;

        if (updateRequired)
        {
            SecurityLevelText = "UPDATE REQUIRED";
            var version = string.IsNullOrWhiteSpace(UpdateVersionText) || UpdateVersionText == "—"
                ? string.Empty
                : $" {UpdateVersionText}";
            SecuritySummary = $"Actualización necesaria · nueva versión{version} disponible";
        }
        else
        {
            SecurityLevelText = _assessmentLevelText;
            SecuritySummary = _baseSecuritySummary;
        }
    }

    private void ApplyUpdateResult(UpdateCheckResult result)
    {
        if (result.UpdateAvailable && result.Manifest is not null)
        {
            _latestManifest = result.Manifest;
            UpdateAvailable = true;
            UpdateVersionText = $"v{result.Manifest.Version}";
            UpdateStatusText = $"Nueva versión v{result.Manifest.Version} disponible";
            UpdateNotes = result.Manifest.Notes;
            StatusMessage = result.Message;
        }
        else
        {
            _latestManifest = null;
            UpdateAvailable = false;
            UpdateStatusText = result.Message;
            UpdateNotes = null;
        }

        UpdateSecurityPresentation();
        (InstallUpdateCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void ApplyMonitorState(MonitorState state)
    {
        MonitorState = state;
        IsMonitoring = state == MonitorState.Running;

        (MonitorStateText, MonitorDetail, MonitoringButtonText) = state switch
        {
            MonitorState.Running => ("Protección activa", "Monitoreando en segundo plano", "Pausar"),
            MonitorState.Starting => ("Iniciando", "Preparando el motor de escaneo", "Pausar"),
            MonitorState.Paused => ("Pausado", "El monitoreo está en pausa", "Reanudar"),
            MonitorState.Faulted => ("Error", "El monitoreo se detuvo por un error", "Reiniciar"),
            _ => ("Detenido", "El monitoreo está detenido", "Iniciar")
        };
    }

    private void UpdateUptime()
    {
        if (!_monitor.IsRunning)
            return;

        var elapsed = DateTimeOffset.Now - _startedAt;
        UptimeText = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
    }

    public void Dispose()
    {
        _uptimeTimer.Stop();
        _monitor.Dispose();
    }
}
