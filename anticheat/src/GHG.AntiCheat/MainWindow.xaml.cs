using System.ComponentModel;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace GHG.AntiCheat;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private Forms.NotifyIcon? _trayIcon;

    public void DisposeViewModel() => _viewModel.Dispose();
    private bool _reallyClose;
    private bool _trayHintShown;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _viewModel.ToastRequested += message =>
            Dispatcher.BeginInvoke(new Action(() => ShowTrayHint(message)));

        _viewModel.AlertRequested += (message, warning) =>
            Dispatcher.BeginInvoke(new Action(() => ShowTrayAlert(message, warning)));

        _viewModel.MinimizeRequested += () =>
            Dispatcher.BeginInvoke(new Action(() => WindowState = WindowState.Minimized));

        _viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.IsGameOnline) &&
                _viewModel.IsGameOnline &&
                !_viewModel.SessionEnded)
            {
                Dispatcher.BeginInvoke(new Action(() => WindowState = WindowState.Minimized));
            }
        };

        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
        StateChanged += (_, _) => UpdateMaximizeGlyph();
        App.Current.SessionEnding += (_, _) => _reallyClose = true;

        CreateTrayIcon();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle)?.AddHook(WindowProc);
        UpdateMaximizeGlyph();
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.Initialize();

        if (_viewModel.Settings.StartMinimized)
        {
            Hide();
            ShowTrayHint("GHG AntiCheat sigue protegiendo tu juego en segundo plano.");
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_reallyClose || _viewModel.IsShuttingDown)
        {
            DisposeTrayIcon();
            return;
        }

        e.Cancel = true;
        Hide();
        ShowTrayHint("GHG AntiCheat sigue activo en la bandeja del sistema. Usá el ícono para volver a abrirlo.");
    }

    private async void OnWindowClosed(object? sender, EventArgs e)
    {
        UpdateMaximizeGlyph();
        try
        {
            await _viewModel.ShutdownAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "Error al cerrar la aplicación", ex);
        }
        finally
        {
            _viewModel.Dispose();
            DisposeTrayIcon();
        }
    }

    private async Task ShutdownWithLoaderAsync()
    {
        // Mostrar loader de 2-3 segundos
        var loader = new Window
        {
            Title = "Cerrando GHG AntiCheat",
            Width = 320,
            Height = 120,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 5, 15)),
            Topmost = true
        };
        var text = new System.Windows.Controls.TextBlock
        {
            Text = "Cerrando GHG AntiCheat y Counter-Strike",
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 240, 250)),
            FontSize = 13,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center
        };
        loader.Content = text;
        loader.Show();

        try
        {
            await _viewModel.ShutdownAndCloseGameAsync();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "Error al cerrar la aplicación", ex);
        }
        finally
        {
            _viewModel.Dispose();
            DisposeTrayIcon();
            loader.Close();
            _reallyClose = true;
            Close();
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (WindowState == WindowState.Maximized)
        {
            var mouse = e.GetPosition(this);
            var ratio = mouse.X / ActualWidth;
            WindowState = WindowState.Normal;
            Left = SystemParameters.WorkArea.Left + ratio * Width - Width / 2;
            Top = SystemParameters.WorkArea.Top + 12;
        }

        try
        {
            DragMove();
        }
        catch
        {
            // DragMove can throw if the mouse button was released early.
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void UpdateMaximizeGlyph()
    {
        if (MaximizeButton is null) return;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "▢";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restaurar" : "Maximizar";
    }

    private void CreateTrayIcon()
    {
        try
        {
            var icon = LoadTrayIcon();
            var menu = new Forms.ContextMenuStrip();

            var open = new Forms.ToolStripMenuItem("Abrir GHG AntiCheat");
            open.Click += (_, _) => Dispatcher.BeginInvoke(new Action(RestoreWindow));

            var activity = new Forms.ToolStripMenuItem("Ver actividad");
            activity.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                RestoreWindow();
                if (_viewModel.NavigateCommand.CanExecute("activity"))
                    _viewModel.NavigateCommand.Execute("activity");
            }));

            var exit = new Forms.ToolStripMenuItem("Salir");
            exit.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _reallyClose = true;
                _ = ShutdownWithLoaderAsync();
            }));

            menu.Items.Add(open);
            menu.Items.Add(activity);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exit);

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = icon,
                Visible = true,
                Text = "GHG AntiCheat · Protección activa",
                ContextMenuStrip = menu
            };

            _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(new Action(RestoreWindow));
        }
        catch (Exception ex)
        {
            AppLogger.Warn("ui", "No se pudo crear el ícono de bandeja", ex);
        }
    }

    private static Drawing.Icon LoadTrayIcon()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                var associated = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
                if (associated is not null) return associated;
            }
        }
        catch
        {
            // Fall back to a system icon.
        }

        return Drawing.SystemIcons.Shield;
    }

    private void RestoreWindow()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ShowTrayHint(string message)
    {
        if (_trayHintShown || _trayIcon is null) return;
        _trayHintShown = true;

        try
        {
            _trayIcon.BalloonTipTitle = "GHG AntiCheat";
            _trayIcon.BalloonTipText = message;
            _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
            _trayIcon.ShowBalloonTip(3500);
        }
        catch
        {
            // Balloon notifications may be disabled by the system.
        }
    }

    private void ShowTrayAlert(string message, bool warning)
    {
        if (_trayIcon is null) return;

        try
        {
            _trayIcon.BalloonTipTitle = "GHG AntiCheat";
            _trayIcon.BalloonTipText = message;
            _trayIcon.BalloonTipIcon = warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info;
            _trayIcon.ShowBalloonTip(5000);
        }
        catch
        {
            // Balloon notifications may be disabled by the system.
        }

        try
        {
            if (warning) SystemSounds.Exclamation.Play();
            else SystemSounds.Asterisk.Play();
        }
        catch
        {
            // Sound is optional.
        }
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon is null) return;

        try
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        catch
        {
            // Ignore tray disposal failures during shutdown.
        }
        finally
        {
            _trayIcon = null;
        }
    }

    // Keep the maximized window inside the current monitor work area.
    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            ApplyWorkArea(hwnd, lParam);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private static void ApplyWorkArea(IntPtr hwnd, IntPtr lParam)
    {
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return;

        var minMax = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        minMax.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
        minMax.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
        minMax.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
        minMax.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
        Marshal.StructureToPtr(minMax, lParam, true);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }
}
