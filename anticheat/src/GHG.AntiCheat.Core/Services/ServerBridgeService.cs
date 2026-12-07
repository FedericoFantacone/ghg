using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ServerBridgeService
{
    public const string ConfigLine = "setinfo \"ghg\" \"1\"";
    public const string Marker = "// GHG AntiCheat - verificacion de presencia";

    private static readonly List<string> WrittenPaths = new();

    public bool EnsureVerificationFile(GameInfo game)
    {
        if (!game.Found) return false;

        var root = game.InstallDirectory;
        if (string.IsNullOrWhiteSpace(root)) return false;

        var cstrike = Path.Combine(root, "cstrike");
        if (!Directory.Exists(cstrike)) return false;

        var path = Path.Combine(cstrike, "config.cfg");

        try
        {
            // Limpiar residuos de sesiones anteriores (cierre forzado, crash, etc.)
            if (File.Exists(path))
            {
                var existing = File.ReadAllLines(path).ToList();
                if (existing.Any(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\"")))
                {
                    existing.RemoveAll(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\""));
                    File.WriteAllLines(path, existing);
                    AppLogger.Info("server-plugin", $"Residuo limpiado en: {path}");
                }
            }

            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();

            lines.RemoveAll(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\""));

            lines.Add(Marker);
            lines.Add(ConfigLine);

            File.WriteAllLines(path, lines);
            AppLogger.Info("server-plugin", $"Verificacion escrita en: {path}");
            if (!WrittenPaths.Contains(path)) WrittenPaths.Add(path);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Warn("server-plugin", $"No se pudo escribir {path}", ex);
            return false;
        }
    }

    public void RemoveVerificationFile()
    {
        // Limpiar la ruta recordada y, si existe, la de la instalación actual.
        var paths = new List<string>(WrittenPaths);

        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(path)) continue;
                var lines = File.ReadAllLines(path).ToList();
                if (!lines.Any(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\""))) continue;

                lines.RemoveAll(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\""));
                File.WriteAllLines(path, lines);
                AppLogger.Info("server-plugin", $"Verificacion eliminada de: {path}");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("server-plugin", $"No se pudo eliminar la verificacion de {path}", ex);
            }
        }

        WrittenPaths.Clear();
    }

    public void CloseGame()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("hl"))
            {
                try
                {
                    proc.Kill(entireProcessTree: true);
                    AppLogger.Info("server-plugin", $"hl.exe (PID {proc.Id}) cerrado.");
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("server-plugin", $"No se pudo cerrar hl.exe (PID {proc.Id})", ex);
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("server-plugin", "Error al cerrar hl.exe", ex);
        }
    }

    /// <summary>
    /// Borra el setinfo y cierra hl.exe. Se llama al cerrar la app.
    /// </summary>
    public async Task ShutdownAndCloseGameAsync(CancellationToken token = default)
    {
        // 1) Cerrar hl.exe primero (forzado, para que no reescriba config.cfg).
        AppLogger.Info("server-plugin", "Cerrando hl.exe...");
        CloseGame();

        // 2) Esperar a que el proceso muera antes de tocar config.cfg.
        try { await Task.Delay(1000, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }

        // 3) Borrar el setinfo de config.cfg.
        RemoveVerificationFile();
        AppLogger.Info("server-plugin", "Verificacion eliminada de config.cfg.");

        // 4) Esperar 2-3 segundos antes de cerrar la app.
        try { await Task.Delay(2000, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }
}
