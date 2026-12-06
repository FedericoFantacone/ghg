using System.Windows;
using System.Windows.Threading;
using GHG.AntiCheat.Core.Infrastructure;

namespace GHG.AntiCheat;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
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
