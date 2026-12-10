using System.Diagnostics;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ServerBridgeService
{
    public const string ConfigLine = "setinfo \"ghg\" \"1\"";
    public const string Marker = "// GHG AntiCheat - verificacion de presencia";

    private static readonly List<string> WrittenPaths = new();
    private static readonly HashSet<string> ReadOnlyPaths = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string RememberFile = Path.Combine(AppPaths.Data, "server-bridge.path");

    public bool EnsureVerificationFile(GameInfo game)
    {
        if (!game.Found) return false;

        var path = ResolveConfigPath(game.InstallDirectory);
        if (path is null) return false;

        var ok = WriteSetInfo(path);
        if (ok) Remember(path);
        return ok;
    }

    /// <summary>
    /// Escribe el setinfo en la última carpeta de CS conocida, aunque el juego
    /// todavía no esté abierto. Se llama al iniciar la app.
    /// </summary>
    public bool EnsureFromRemembered()
    {
        var paths = ReadRememberedPaths();

        foreach (var candidate in CollectConfigCandidates())
        {
            if (!paths.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                paths.Add(candidate);
        }

        var wrote = false;
        foreach (var path in paths)
        {
            if (!File.Exists(path)) continue;
            if (WriteSetInfo(path))
            {
                Remember(path);
                wrote = true;
            }
        }

        return wrote;
    }

    public string? ReadConfigPlayerName()
    {
        var paths = ReadRememberedPaths();
        if (paths.Count == 0) paths = CollectConfigCandidates();

        foreach (var path in paths)
        {
            if (!File.Exists(path)) continue;

            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    var trimmed = line.Trim();
                    if (!trimmed.StartsWith("name ", StringComparison.OrdinalIgnoreCase)) continue;

                    var start = trimmed.IndexOf('"');
                    var end = trimmed.LastIndexOf('"');
                    if (start >= 0 && end > start)
                    {
                        var value = trimmed[(start + 1)..end].Trim();
                        if (!string.IsNullOrWhiteSpace(value)) return value;
                    }
                }
            }
            catch
            {
                // Optional value.
            }
        }

        return null;
    }

    private static List<string> CollectConfigCandidates()
    {
        var candidates = new List<string>();

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try { candidates.Add(Path.GetFullPath(path)); }
            catch { /* Ruta invalida. */ }
        }

        var steam = AppPaths.GetSteamInstallPath();
        if (!string.IsNullOrWhiteSpace(steam))
        {
            Add(Path.Combine(steam!, "steamapps", "common", "Half-Life", "cstrike", "config.cfg"));
            Add(Path.Combine(steam!, "steamapps", "common", "Half-Life", "valve", "config.cfg"));
        }

        foreach (var drive in new[] { "C", "D", "E", "F" })
        {
            Add($@"{drive}:\Program Files (x86)\Steam\steamapps\common\Half-Life\cstrike\config.cfg");
            Add($@"{drive}:\Program Files\Steam\steamapps\common\Half-Life\cstrike\config.cfg");
            Add($@"{drive}:\Games\Half-Life\cstrike\config.cfg");
            Add($@"{drive}:\CS1.6\cstrike\config.cfg");
            Add($@"{drive}:\Counter-Strike 1.6\cstrike\config.cfg");
            Add($@"{drive}:\games\Counter-Strike 1.6\cstrike\config.cfg");
            Add($@"{drive}:\games\CS1.6\cstrike\config.cfg");
            Add($@"{drive}:\games\CS 1.6\cstrike\config.cfg");
            Add($@"{drive}:\games\Counter-Strike\cstrike\config.cfg");

            try
            {
                var gamesDir = $@"{drive}:\games";
                if (Directory.Exists(gamesDir))
                {
                    foreach (var sub in Directory.EnumerateDirectories(gamesDir))
                    {
                        var cfg = Path.Combine(sub, "cstrike", "config.cfg");
                        if (File.Exists(cfg)) Add(cfg);
                    }
                }
            }
            catch
            {
                // Carpeta inaccesible.
            }
        }

        return candidates
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void RemoveVerificationFile()
    {
        var paths = new List<string>(WrittenPaths);
        paths.AddRange(ReadRememberedPaths());
        paths.AddRange(CollectConfigCandidates());

        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!File.Exists(path)) continue;

                // Si el archivo volvió a quedar en modo lectura, se habilita
                // solo para poder quitar la verificación; al final se restaura.
                EnsureWritable(path);

                var lines = File.ReadAllLines(path).ToList();
                if (!lines.Any(IsOurs)) continue;

                var kept = lines.Where(l => !IsOurs(l)).ToList();
                File.WriteAllLines(path, kept);
                AppLogger.Info("server-plugin", $"Verificacion eliminada de: {path}");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("server-plugin", $"No se pudo eliminar la verificacion de {path}", ex);
            }
        }

        WrittenPaths.Clear();
        RestoreReadOnly();
    }

    public void CloseGame()
    {
        foreach (var name in GameDetector.GameProcessNames)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(name);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("server-plugin", $"No se pudieron listar procesos {name}.exe", ex);
                continue;
            }

            foreach (var proc in processes)
            {
                try
                {
                    var path = NativeMethods.GetProcessPath(proc.Id);
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        try { path = proc.MainModule?.FileName; } catch { /* access denied */ }
                    }

                    if (!IsGameProcess(name, path))
                        continue;

                    proc.Kill(entireProcessTree: true);
                    AppLogger.Info("server-plugin", $"{name}.exe (PID {proc.Id}) cerrado.");
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("server-plugin", $"No se pudo cerrar {name}.exe (PID {proc.Id})", ex);
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
    }

    private static bool IsGameProcess(string name, string? path)
    {
        // "cs" es un nombre genérico: exigir una ruta que parezca una instalación de CS.
        if (name.Equals("cs", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrWhiteSpace(path) && LooksLikeGamePath(path);

        // Para hl/cstrike/counter-strike, si conocemos la ruta verificamos que el
        // ejecutable coincida, para no cerrar un proceso homónimo.
        if (!string.IsNullOrWhiteSpace(path))
        {
            var fileName = Path.GetFileName(path);
            if (!string.Equals(fileName, $"{name}.exe", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool LooksLikeGamePath(string path)
    {
        return path.Contains("cstrike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("counter-strike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("counter strike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("half-life", StringComparison.OrdinalIgnoreCase)
            || path.Contains("half life", StringComparison.OrdinalIgnoreCase)
            || path.Contains("cs 1.6", StringComparison.OrdinalIgnoreCase)
            || path.Contains("cs1.6", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Al cerrar: cierra el cliente de CS (hl/cstrike/cs/counter-strike, forzado
    /// para que no reescriba config.cfg), borra el setinfo y espera 2 s.
    /// </summary>
    public async Task ShutdownAndCloseGameAsync(CancellationToken token = default)
    {
        AppLogger.Info("server-plugin", "Cerrando cliente de Counter-Strike...");
        CloseGame();

        try { await Task.Delay(1000, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }

        RemoveVerificationFile();
        AppLogger.Info("server-plugin", "Verificacion eliminada de config.cfg.");

        try { await Task.Delay(2000, token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }

    private static bool WriteSetInfo(string path)
    {
        try
        {
            if (File.Exists(path))
                EnsureWritable(path);

            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();

            // Si la verificación ya está completa no se reescribe el archivo.
            // Antes se guardaba config.cfg en cada escaneo (cada 8 s) y eso
            // generaba I/O innecesario y microtirones durante la partida.
            var hasMarker = lines.Any(l => l.Contains(Marker, StringComparison.Ordinal));
            var hasSetInfo = lines.Any(l =>
                l.Contains("setinfo \"ghg\"", StringComparison.OrdinalIgnoreCase));

            if (hasMarker && hasSetInfo)
            {
                if (!WrittenPaths.Contains(path)) WrittenPaths.Add(path);
                return true;
            }

            lines.RemoveAll(IsOurs);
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

    private static bool IsOurs(string line) =>
        line.Contains(Marker) || line.Contains("setinfo \"ghg\"", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Quita temporalmente el atributo de solo lectura para poder escribir la
    /// verificación. El estado original se restaura al cerrar el anticheat.
    /// </summary>
    private static void EnsureWritable(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) == 0)
                return;

            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            ReadOnlyPaths.Add(path);
            AppLogger.Info("server-plugin", $"Modo lectura quitado temporalmente: {path}");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("server-plugin", $"No se pudo quitar el modo lectura de {path}", ex);
        }
    }

    private static void RestoreReadOnly()
    {
        if (ReadOnlyPaths.Count == 0) return;

        foreach (var path in ReadOnlyPaths.ToList())
        {
            try
            {
                if (!File.Exists(path))
                {
                    ReadOnlyPaths.Remove(path);
                    continue;
                }

                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) == 0)
                {
                    File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
                    AppLogger.Info("server-plugin", $"Modo lectura restaurado: {path}");
                }

                ReadOnlyPaths.Remove(path);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("server-plugin", $"No se pudo restaurar el modo lectura de {path}", ex);
            }
        }
    }

    private static void Remember(string path)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            var paths = ReadRememberedPaths();
            if (!paths.Contains(path, StringComparer.OrdinalIgnoreCase))
                paths.Add(path);
            File.WriteAllLines(RememberFile, paths);
        }
        catch
        {
            // No es crítico.
        }
    }

    private static List<string> ReadRememberedPaths()
    {
        var paths = new List<string>();
        try
        {
            if (!File.Exists(RememberFile)) return paths;
            foreach (var line in File.ReadAllLines(RememberFile))
            {
                var path = line.Trim();
                if (path.Length == 0) continue;
                if (!paths.Contains(path, StringComparer.OrdinalIgnoreCase))
                    paths.Add(path);
            }
        }
        catch
        {
            // Sin memoria de rutas.
        }

        return paths;
    }

    private static string? ResolveConfigPath(string? installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory)) return null;

        var root = installDirectory!;
        var cstrike = Path.Combine(root, "cstrike");
        if (Directory.Exists(cstrike))
            return Path.Combine(cstrike, "config.cfg");

        if (File.Exists(Path.Combine(root, "config.cfg")) ||
            File.Exists(Path.Combine(root, "liblist.gam")))
            return Path.Combine(root, "config.cfg");

        return Path.Combine(cstrike, "config.cfg");
    }
}
