using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GHG.AntiCheat.Core.Infrastructure;

namespace GHG.AntiCheat;

public partial class App : Application
{
    private const string SingleInstanceName = @"Local\GHG.AntiCheat.SingleInstance";
    private Mutex? _singleInstance;

    private MonitoringService? _monitor;

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (Current?.MainWindow is MainWindow mw)
                mw.DisposeViewModel();
        }
        catch { /* best effort */ }

        try
        {
            _singleInstance?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread (e.g. startup was rejected).
        }
        finally
        {
            _singleInstance?.Dispose();
        }

        base.OnExit(e);
    }
    {
        _singleInstance = new Mutex(true, SingleInstanceName, out var created);
        if (!created)
        {
            MessageBox.Show(
                "GHG AntiCheat ya está abierto. Revisá el ícono en la bandeja del sistema.",
                "GHG AntiCheat",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        AppPaths.EnsureCreated();
        AppLogger.Initialize();
        NativeBootstrap.EnsureClientModule("GHGClient.dll");

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                AppLogger.Error("app", "Excepción no controlada", ex);
                TryShowError(ex.Message);
            }
        };

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            if (Current?.MainWindow is MainWindow mw)
                mw.DisposeViewModel();
        }
        catch { /* best effort */ }

        try
        {
            _singleInstance?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread (e.g. startup was rejected).
        }
        finally
        {
            _singleInstance?.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLogger.Error("app", "Excepción no controlada en la interfaz", e.Exception);
        TryShowError(e.Exception.Message);
        e.Handled = true;
    }

    private static void TryShowError(string message)
    {
        try
        {
            MessageBox.Show(
                $"Ocurrió un error inesperado en GHG AntiCheat.\n\n{message}\n\nEl detalle se guardó en:\n{AppPaths.LogFile}",
                "GHG AntiCheat",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Never fail while reporting a failure.
        }
    }
}
