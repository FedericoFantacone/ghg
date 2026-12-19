using System.Diagnostics;
using System.Text.RegularExpressions;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;
using Microsoft.Win32;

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
        if (paths.Count == 0) paths = CollectConfigCandidates(includeDiscovery: false);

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

    private static List<string> CollectConfigCandidates(bool includeDiscovery = true)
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
            Add($@"{drive}:\Program Files (x86)\Counter-Strike 1.6\cstrike\config.cfg");
            Add($@"{drive}:\Program Files (x86)\Counter-Strike 1.6\valve\config.cfg");
            Add($@"{drive}:\Program Files\Counter-Strike 1.6\cstrike\config.cfg");
            Add($@"{drive}:\Program Files\Counter-Strike 1.6\valve\config.cfg");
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
                        AddDirectoryConfigs(sub, Add);
                }

                var juegosDir = $@"{drive}:\Juegos";
                if (Directory.Exists(juegosDir))
                {
                    foreach (var sub in Directory.EnumerateDirectories(juegosDir))
                        AddDirectoryConfigs(sub, Add);
                }
            }
            catch
            {
                // Carpeta inaccesible.
            }
        }

        if (includeDiscovery)
        {
            AddRegistryInstalls(Add);
            AddExecutableHistoryCandidates(Add);
            AddSteamLibraries(Add);
            DiscoverInstallDirectories(Add);
        }

        return candidates
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddDirectoryConfigs(string? directory, Action<string?> add)
    {
        if (string.IsNullOrWhiteSpace(directory)) return;

        try
        {
            var full = Path.GetFullPath(directory.Trim().Trim('"'));

            if (IsGameInstallDirectory(full))
            {
                add(Path.Combine(full, "cstrike", "config.cfg"));
                add(Path.Combine(full, "valve", "config.cfg"));
                add(Path.Combine(full, "config.cfg"));
                return;
            }

            // Algunos registros/instaladores apuntan directo a la carpeta cstrike.
            if (string.Equals(Path.GetFileName(full), "cstrike", StringComparison.OrdinalIgnoreCase))
            {
                add(Path.Combine(full, "config.cfg"));
                var parent = Directory.GetParent(full)?.FullName;
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    add(Path.Combine(parent, "valve", "config.cfg"));
                    add(Path.Combine(parent, "config.cfg"));
                }
            }
        }
        catch
        {
            // Ruta inválida o inaccesible.
        }
    }

    private static bool IsGameInstallDirectory(string directory)
    {
        try
        {
            return Directory.Exists(Path.Combine(directory, "cstrike")) ||
                   File.Exists(Path.Combine(directory, "liblist.gam")) ||
                   File.Exists(Path.Combine(directory, "cstrike", "config.cfg"));
        }
        catch
        {
            return false;
        }
    }

    private static void AddRegistryInstalls(Action<string?> add)
    {
        var settingsSubkeys = new[]
        {
            @"Software\Valve\Half-Life\Settings",
            @"SOFTWARE\Valve\Half-Life\Settings",
            @"SOFTWARE\WOW6432Node\Valve\Half-Life\Settings",
        };

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            foreach (var subkey in settingsSubkeys)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(subkey);
                    if (key?.GetValue("InstallPath") is string install && !string.IsNullOrWhiteSpace(install))
                        AddDirectoryConfigs(install, add);
                }
                catch
                {
                    // Clave no accesible.
                }
            }
        }

        var uninstallPaths = new[]
        {
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        };

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            foreach (var uninstallPath in uninstallPaths)
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var root = baseKey.OpenSubKey(uninstallPath);
                    if (root is null) continue;

                    foreach (var subName in root.GetSubKeyNames())
                    {
                        try
                        {
                            using var sub = root.OpenSubKey(subName);
                            if (sub is null) continue;

                            var displayName = sub.GetValue("DisplayName") as string ?? string.Empty;
                            if (!LooksLikeGameProduct(displayName)) continue;

                            AddDirectoryConfigs(sub.GetValue("InstallLocation") as string, add);
                            AddDirectoryConfigs(ExtractDirectoryFromCommand(sub.GetValue("DisplayIcon") as string), add);
                            AddDirectoryConfigs(ExtractDirectoryFromCommand(sub.GetValue("UninstallString") as string), add);
                        }
                        catch
                        {
                            // Entrada individual inaccesible.
                        }
                    }
                }
                catch
                {
                    // Rama de desinstalación inaccesible.
                }
            }
        }
    }

    private static bool LooksLikeGameProduct(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return name.Contains("Counter-Strike", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Counter Strike", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("CounterStrike", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Half-Life", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Half Life", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("CS 1.6", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("CS1.6", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("GSClient", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractDirectoryFromCommand(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;

        try
        {
            var text = command.Trim();
            if (text.StartsWith('"'))
            {
                var endQuote = text.IndexOf('"', 1);
                if (endQuote > 1) text = text[1..endQuote];
            }
            else
            {
                var exeIndex = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeIndex >= 0) text = text[..(exeIndex + 4)];
                var space = text.IndexOf(' ');
                if (space > 0) text = text[..space];
            }

            if (File.Exists(text)) return Path.GetDirectoryName(text);
            if (Directory.Exists(text)) return text;
            return Path.GetDirectoryName(text);
        }
        catch
        {
            return null;
        }
    }

    private static void AddSteamLibraries(Action<string?> add)
    {
        var steam = AppPaths.GetSteamInstallPath();
        if (string.IsNullOrWhiteSpace(steam)) return;

        var vdf = Path.Combine(steam!, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) return;

        try
        {
            foreach (var line in File.ReadLines(vdf))
            {
                var match = Regex.Match(line, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                if (!match.Success) continue;

                var library = match.Groups[1].Value.Replace("\\\\", "\\");
                add(Path.Combine(library, "steamapps", "common", "Half-Life", "cstrike", "config.cfg"));
                add(Path.Combine(library, "steamapps", "common", "Half-Life", "valve", "config.cfg"));
                add(Path.Combine(library, "steamapps", "common", "Counter-Strike", "cstrike", "config.cfg"));
            }
        }
        catch
        {
            // libraryfolders.vdf ilegible.
        }
    }

    private static void AddExecutableHistoryCandidates(Action<string?> add)
    {
        var historyKeys = new[]
        {
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache",
            @"Software\Microsoft\Windows\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store",
        };

        foreach (var keyPath in historyKeys)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(keyPath);
                if (key is null) continue;

                foreach (var rawName in key.GetValueNames())
                {
                    if (string.IsNullOrWhiteSpace(rawName)) continue;

                    var candidate = rawName;
                    foreach (var suffix in new[] { ".FriendlyAppName", ".ApplicationCompany" })
                    {
                        if (candidate.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        {
                            candidate = candidate[..^suffix.Length];
                            break;
                        }
                    }

                    var fileName = Path.GetFileName(candidate);
                    if (!IsGameExecutable(fileName)) continue;

                    AddDirectoryConfigs(Path.GetDirectoryName(candidate), add);
                }
            }
            catch
            {
                // Historial de ejecución inaccesible.
            }
        }
    }

    private static bool IsGameExecutable(string fileName) =>
        fileName.Equals("hl.exe", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("cstrike.exe", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("cs.exe", StringComparison.OrdinalIgnoreCase) ||
        fileName.Equals("counter-strike.exe", StringComparison.OrdinalIgnoreCase);

    private static void DiscoverInstallDirectories(Action<string?> add)
    {
        var roots = new List<string>();

        void AddRoot(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                var full = Path.GetFullPath(path);
                if (Directory.Exists(full) && !roots.Contains(full, StringComparer.OrdinalIgnoreCase))
                    roots.Add(full);
            }
            catch
            {
                // Ruta inválida.
            }
        }

        // Primero las carpetas del usuario y Program Files: ahí suelen estar
        // las instalaciones No-Steam portables. Las raíces de disco van al final.
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddRoot(Path.Combine(profile, "Downloads"));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddRoot(Path.Combine(profile, "OneDrive"));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        AddRoot(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;

                var root = drive.RootDirectory.FullName;
                AddRoot(Path.Combine(root, "games"));
                AddRoot(Path.Combine(root, "Juegos"));
                AddRoot(Path.Combine(root, "Program Files"));
                AddRoot(Path.Combine(root, "Program Files (x86)"));
                AddRoot(root);
            }
        }
        catch
        {
            // Sin acceso a unidades.
        }

        var skipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "Users", "Program Files", "Program Files (x86)", "ProgramData",
            "$Recycle.Bin", "System Volume Information", "Recovery", "PerfLogs",
            "Config.Msi", "Steam", "WindowsApps", "Common Files", "Microsoft",
            "node_modules", ".git", "AppData", "Temp", "Documents and Settings",
        };

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(string Directory, int Depth)>();
        for (var index = roots.Count - 1; index >= 0; index--)
        {
            if (visited.Add(roots[index]))
                pending.Push((roots[index], 0));
        }

        var stopwatch = Stopwatch.StartNew();
        var examined = 0;

        while (pending.Count > 0 && examined++ < 4500 && stopwatch.ElapsedMilliseconds < 900)
        {
            var (directory, depth) = pending.Pop();

            if (IsGameInstallDirectory(directory))
            {
                AddDirectoryConfigs(directory, add);
                continue;
            }

            if (depth >= 2) continue;

            IEnumerable<string> subdirectories;
            try
            {
                subdirectories = Directory.EnumerateDirectories(directory);
            }
            catch
            {
                continue;
            }

            var children = new List<string>();
            foreach (var sub in subdirectories)
            {
                try
                {
                    var name = Path.GetFileName(sub);
                    if (string.IsNullOrEmpty(name) || skipNames.Contains(name)) continue;
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue;
                    children.Add(sub);
                }
                catch
                {
                    // Subcarpeta inaccesible.
                }
            }

            for (var index = children.Count - 1; index >= 0; index--)
            {
                var sub = children[index];
                if (visited.Add(sub))
                    pending.Push((sub, depth + 1));
            }
        }
    }

    public void RemoveVerificationFile()
    {
        var paths = new List<string>(WrittenPaths);
        paths.AddRange(ReadRememberedPaths());
        paths.AddRange(CollectConfigCandidates(includeDiscovery: false));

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

    internal static bool LooksLikeGamePath(string path)
    {
        return path.Contains("cstrike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("counter-strike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("counter strike", StringComparison.OrdinalIgnoreCase)
            || path.Contains("half-life", StringComparison.OrdinalIgnoreCase)
            || path.Contains("half life", StringComparison.OrdinalIgnoreCase)
            || path.Contains("cs 1.6", StringComparison.OrdinalIgnoreCase)
            || path.Contains("cs1.6", StringComparison.OrdinalIgnoreCase)
            || path.Contains("gsclient", StringComparison.OrdinalIgnoreCase);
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
