using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using GHG.AntiCheat.Core.Infrastructure;

namespace GHG.AntiCheat;

public partial class App : Application
{
    private const string SingleInstanceName = @"Local\GHG.AntiCheat.SingleInstance";
    private Mutex? _singleInstance;
    private bool _ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Verificación extra además del mutex: una instancia elevada puede
        // impedir el acceso al mutex desde otra integridad.
        try
        {
            var running = System.Diagnostics.Process.GetProcessesByName("GHG.AntiCheat")
                .Any(p => p.Id != Environment.ProcessId);
            if (running)
            {
                MessageBox.Show(
                    "GHG AntiCheat ya está abierto. Revisá el ícono en la bandeja del sistema.",
                    "GHG AntiCheat",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }
        }
        catch
        {
            // Si no se puede comprobar, seguir con el mutex.
        }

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

        _ownsInstance = true;

        AppPaths.EnsureCreated();
        AppLogger.Initialize();
        NativeBootstrap.EnsureClientModule("GHGClient.dll");

        // Quitar la setinfo si Windows se apaga/cierra sesión o si el proceso termina.
        SystemEvents.SessionEnding += (_, _) => CleanupVerification();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupVerification();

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
        // Solo la instancia dueña limpia. Una segunda instancia rechazada no
        // debe tocar el juego ni el config de la primera.
        if (_ownsInstance)
            CleanupVerification();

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

    private static void CleanupVerification()
    {
        try
        {
            var bridge = new GHG.AntiCheat.Core.Services.ServerBridgeService();
            bridge.RemoveVerificationFile();
        }
        catch { /* best effort */ }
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
