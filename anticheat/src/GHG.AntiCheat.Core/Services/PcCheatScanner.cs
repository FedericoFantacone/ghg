using System.IO;
using System.Runtime.InteropServices;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;
using Microsoft.Win32;

namespace GHG.AntiCheat.Core.Services;

/// <summary>
/// Búsqueda de marcas fuertes de cheats en todo el PC: nombres de archivos,
/// claves de registro de instalación/ejecución y Prefetch.
/// Solo usa marcas concretas (nada de fragmentos genéricos) para evitar
/// falsos positivos.
/// </summary>
public sealed class PcCheatScanner
{
    private const int MaxFindings = 50;

    private static readonly string[] FileExtensions =
    {
        ".exe", ".dll", ".asi", ".sys", ".zip", ".rar", ".7z", ".msi"
    };

    private static readonly string[] SkipDirectoryParts =
    {
        @"\windows\winsxs\",
        @"\windows\system32\driverstore\",
        @"\windows\servicing\",
        @"\$recycle.bin\",
        @"\system volume information\",
    };

    private static readonly string[] UninstallPaths =
    {
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
    };

    private static readonly string[] RecentDocsPaths =
    {
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs",
    };

    private static readonly string[] MuiCachePaths =
    {
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache",
    };

    private static readonly string[] CompatStorePaths =
    {
        @"Software\Microsoft\Windows\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store",
    };

    public List<Finding> ScanAll(CancellationToken token)
    {
        var findings = new List<Finding>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ScanRegistry(findings, seen);
        token.ThrowIfCancellationRequested();

        // Escaneo liviano: solo carpetas donde suelen aparecer los cheats
        // descargados. Recorrer todas las unidades cada 30 minutos generaba
        // un pico de CPU y disco innecesario.
        ScanFiles(GetQuickScanRoots(), findings, seen, token, maxDepth: 4);

        return findings;
    }

    private static IEnumerable<string> GetQuickScanRoots()
    {
        var roots = new List<string>();
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (Directory.Exists(path)) roots.Add(Path.GetFullPath(path));
            }
            catch
            {
                // Ruta inválida o inaccesible.
            }
        }

        Add(Path.Combine(user, "Desktop"));
        Add(Path.Combine(user, "Downloads"));
        Add(Path.Combine(user, "Documents"));
        Add(Path.Combine(local, "Temp"));

        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public List<Finding> ScanRegistryOnly()
    {
        var findings = new List<Finding>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScanRegistry(findings, seen);
        return findings;
    }

    /// <summary>Para pruebas: escanea solo las carpetas indicadas.</summary>
    public List<Finding> ScanFilesIn(IEnumerable<string> roots, CancellationToken token)
    {
        var findings = new List<Finding>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ScanFiles(roots, findings, seen, token, maxDepth: 8);
        return findings;
    }

    private static void ScanRegistry(List<Finding> findings, HashSet<string> seen)
    {
        try
        {
            using var hkcu = Registry.CurrentUser;
            ScanUninstall(hkcu, "HKCU", findings, seen);
            ScanKeyValues(hkcu, RecentDocsPaths, "REG_CHEAT_RECENT", "Archivo reciente con nombre de cheat", findings, seen);
            ScanRecentDocsSubkeys(hkcu, findings, seen);
            ScanKeyValues(hkcu, MuiCachePaths, "REG_CHEAT_EXEC", "Ejecución registrada de un cheat", findings, seen);
            ScanKeyValues(hkcu, CompatStorePaths, "REG_CHEAT_EXEC", "Ejecución registrada de un cheat", findings, seen);
            ScanUserAssist(hkcu, findings, seen);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("pc-scan", "No se pudo revisar el registro del usuario", ex);
        }

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                ScanUninstall(hklm, view == RegistryView.Registry32 ? "HKLM\\WOW6432" : "HKLM", findings, seen);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("pc-scan", "No se pudo revisar el registro de máquina", ex);
            }
        }

        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            ScanKeyValues(hklm, CompatStorePaths, "REG_CHEAT_EXEC", "Ejecución registrada de un cheat", findings, seen);
            ScanServices(hklm, findings, seen);
            ScanBam(hklm, findings, seen);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("pc-scan", "No se pudieron revisar ejecuciones del sistema", ex);
        }

        ScanPrefetch(findings, seen);
    }

    private static void ScanUninstall(RegistryKey root, string source, List<Finding> findings, HashSet<string> seen)
    {
        foreach (var path in UninstallPaths)
        {
            using var uninstall = root.OpenSubKey(path);
            if (uninstall is null) continue;

            foreach (var subName in uninstall.GetSubKeyNames())
            {
                using var sub = uninstall.OpenSubKey(subName);
                if (sub is null) continue;

                var displayName = sub.GetValue("DisplayName") as string;
                if (string.IsNullOrWhiteSpace(displayName)) continue;

                AddBrandFinding(
                    findings,
                    seen,
                    "REG_CHEAT_INSTALL",
                    "Instalación de cheat en el registro",
                    displayName!,
                    $"{source}\\{path}\\{subName}",
                    GetKeyLastWrite(sub));
            }
        }
    }

    private static void ScanKeyValues(
        RegistryKey root,
        IEnumerable<string> paths,
        string codePrefix,
        string title,
        List<Finding> findings,
        HashSet<string> seen)
    {
        foreach (var path in paths)
        {
            using var key = root.OpenSubKey(path);
            if (key is null) continue;

            var lastWrite = GetKeyLastWrite(key);
            foreach (var valueName in key.GetValueNames())
            {
                if (valueName.Equals("MRUListEx", StringComparison.OrdinalIgnoreCase))
                    continue;

                AddBrandFinding(findings, seen, codePrefix, title, valueName, path, lastWrite);
            }
        }
    }

    private static void ScanRecentDocsSubkeys(RegistryKey hkcu, List<Finding> findings, HashSet<string> seen)
    {
        foreach (var path in RecentDocsPaths)
        {
            using var root = hkcu.OpenSubKey(path);
            if (root is null) continue;

            foreach (var subName in root.GetSubKeyNames())
            {
                using var sub = root.OpenSubKey(subName);
                if (sub is null) continue;

                var lastWrite = GetKeyLastWrite(sub);
                foreach (var valueName in sub.GetValueNames())
                {
                    AddBrandFinding(
                        findings,
                        seen,
                        "REG_CHEAT_RECENT",
                        "Archivo reciente con nombre de cheat",
                        valueName,
                        $"{path}\\{subName}",
                        lastWrite);
                }
            }
        }
    }

    private static void ScanUserAssist(RegistryKey hkcu, List<Finding> findings, HashSet<string> seen)
    {
        using var root = hkcu.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
        if (root is null) return;

        foreach (var guid in root.GetSubKeyNames())
        {
            using var count = root.OpenSubKey($@"{guid}\Count");
            if (count is null) continue;

            var lastWrite = GetKeyLastWrite(count);
            foreach (var valueName in count.GetValueNames())
            {
                var decoded = Rot13(valueName);
                var lastRun = ParseUserAssistTime(count.GetValue(valueName) as byte[]);
                AddBrandFinding(
                    findings,
                    seen,
                    "REG_CHEAT_EXEC",
                    "Ejecución registrada de un cheat",
                    decoded,
                    $@"UserAssist\{guid}\Count",
                    lastRun ?? lastWrite);
            }
        }
    }

    private static void ScanServices(RegistryKey hklm, List<Finding> findings, HashSet<string> seen)
    {
        using var services = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        if (services is null) return;

        foreach (var subName in services.GetSubKeyNames())
        {
            using var sub = services.OpenSubKey(subName);
            if (sub is null) continue;

            var lastWrite = GetKeyLastWrite(sub);
            AddBrandFinding(
                findings,
                seen,
                "REG_CHEAT_SERVICE",
                "Servicio con nombre de cheat",
                subName,
                $@"SYSTEM\CurrentControlSet\Services\{subName}",
                lastWrite);
        }
    }

    private static void ScanBam(RegistryKey hklm, List<Finding> findings, HashSet<string> seen)
    {
        using var root = hklm.OpenSubKey(
            @"SYSTEM\CurrentControlSet\Services\bam\State\UserSettings");
        if (root is null) return;

        foreach (var sid in root.GetSubKeyNames())
        {
            using var user = root.OpenSubKey(sid);
            if (user is null) continue;

            var lastWrite = GetKeyLastWrite(user);
            foreach (var valueName in user.GetValueNames())
            {
                var lastRun = ParseBamTime(user.GetValue(valueName) as byte[]);
                AddBrandFinding(
                    findings,
                    seen,
                    "REG_CHEAT_EXEC",
                    "Ejecución registrada de un cheat",
                    valueName,
                    $@"BAM\{sid}",
                    lastRun ?? lastWrite);
            }
        }
    }

    private static void ScanPrefetch(List<Finding> findings, HashSet<string> seen)
    {
        try
        {
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var prefetch = Path.Combine(windows, "Prefetch");
            if (!Directory.Exists(prefetch)) return;

            foreach (var file in Directory.EnumerateFiles(prefetch, "*.pf"))
            {
                AddBrandFinding(
                    findings,
                    seen,
                    "PREFETCH_CHEAT",
                    "Ejecución de cheat en Prefetch",
                    Path.GetFileName(file),
                    prefetch,
                    File.GetLastWriteTime(file));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("pc-scan", "No se pudo revisar Prefetch", ex);
        }
    }

    private static void ScanFiles(
        IEnumerable<string> roots,
        List<Finding> findings,
        HashSet<string> seen,
        CancellationToken token,
        int maxDepth)
    {
        foreach (var root in roots)
        {
            try
            {
                foreach (var file in EnumerateFiles(root, maxDepth))
                {
                    token.ThrowIfCancellationRequested();
                    if (findings.Count >= MaxFindings) return;

                    var lowerPath = file.ToLowerInvariant();
                    if (SkipDirectoryParts.Any(part => lowerPath.Contains(part)))
                        continue;

                    var extension = Path.GetExtension(file).ToLowerInvariant();
                    if (!FileExtensions.Contains(extension)) continue;

                    var name = Path.GetFileName(file);
                    var lastWrite = File.GetLastWriteTime(file);

                    var match = CheatSignatures.MatchKnownBrand(name);
                    if (match is not null)
                    {
                        AddFileFinding(findings, seen, name, file, lastWrite, match.Value.Token);
                        continue;
                    }

                    var directory = Path.GetDirectoryName(file);
                    if (!string.IsNullOrWhiteSpace(directory))
                    {
                        var dirName = Path.GetFileName(directory);
                        var dirMatch = CheatSignatures.MatchKnownBrand(dirName);
                        if (dirMatch is not null && IsStrongDirectoryBrand(dirMatch.Value.Token))
                        {
                            AddFileFinding(
                                findings,
                                seen,
                                $"{dirName}\\",
                                directory!,
                                Directory.GetLastWriteTime(directory),
                                dirMatch.Value.Token);
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppLogger.Warn("pc-scan", $"No se pudo recorrer {root}", ex);
            }
        }
    }

    private static IEnumerable<string> EnumerateFiles(string root, int maxDepth)
    {
        var pending = new Queue<(string Directory, int Depth)>();
        pending.Enqueue((root, 0));

        while (pending.Count > 0)
        {
            var (directory, depth) = pending.Dequeue();

            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(directory); }
            catch { continue; }

            foreach (var file in files) yield return file;

            if (depth >= maxDepth) continue;

            IEnumerable<string> subdirectories;
            try { subdirectories = Directory.EnumerateDirectories(directory); }
            catch { continue; }

            foreach (var subdirectory in subdirectories)
            {
                try
                {
                    if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) != 0)
                        continue;
                }
                catch
                {
                    continue;
                }

                pending.Enqueue((subdirectory, depth + 1));
            }
        }
    }

    private static void AddFileFinding(
        List<Finding> findings,
        HashSet<string> seen,
        string name,
        string path,
        DateTime lastWrite,
        string token)
    {
        var code = $"PC_CHEAT_FILE_{Sanitize(token)}";
        var detail = $"{name} · {path} · última modificación: {lastWrite:dd/MM/yyyy HH:mm}";
        if (!seen.Add(code + "|" + detail)) return;

        findings.Add(new Finding(
            code,
            "Archivo de cheat encontrado en el PC",
            SecurityLevel.Detected,
            detail));
        AppLogger.Warn("pc-scan", $"Cheat por nombre: {detail}");
    }

    private static void AddBrandFinding(
        List<Finding> findings,
        HashSet<string> seen,
        string codePrefix,
        string title,
        string value,
        string source,
        DateTime? time)
    {
        var match = CheatSignatures.MatchKnownBrand(value);
        if (match is null) return;

        var code = $"{codePrefix}_{Sanitize(match.Value.Token)}";
        var when = time.HasValue ? $" · {time.Value.ToLocalTime():dd/MM/yyyy HH:mm}" : "";
        var detail = $"{value} · {source}{when}";
        if (!seen.Add(code + "|" + detail)) return;

        findings.Add(new Finding(code, title, SecurityLevel.Detected, detail));
        AppLogger.Warn("pc-scan", $"Cheat en registro: {detail}");
    }

    private static DateTime? GetKeyLastWrite(RegistryKey key)
    {
        try
        {
            var result = RegQueryInfoKey(
                key.Handle.DangerousGetHandle(),
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                out var fileTime);

            if (result != 0) return null;

            var value = ((long)fileTime.dwHighDateTime << 32) | fileTime.dwLowDateTime;
            return value > 0 ? DateTime.FromFileTimeUtc(value) : null;
        }
        catch
        {
            return null;
        }
    }

    private static DateTime? ParseUserAssistTime(byte[]? data)
    {
        if (data is null || data.Length < 68) return null;

        try
        {
            var fileTime = BitConverter.ToInt64(data, 60);
            return IsValidFileTime(fileTime) ? DateTime.FromFileTimeUtc(fileTime) : null;
        }
        catch
        {
            return null;
        }
    }

    private static DateTime? ParseBamTime(byte[]? data)
    {
        if (data is null || data.Length < 16) return null;

        try
        {
            // BAM guarda un FILETIME en el encabezado; el offset varía entre
            // versiones de Windows. Probamos el offset habitual y validamos.
            var fileTime = BitConverter.ToInt64(data, 8);
            if (IsValidFileTime(fileTime)) return DateTime.FromFileTimeUtc(fileTime);

            fileTime = BitConverter.ToInt64(data, 0);
            return IsValidFileTime(fileTime) ? DateTime.FromFileTimeUtc(fileTime) : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsValidFileTime(long value)
    {
        if (value <= 0) return false;
        try
        {
            var date = DateTime.FromFileTimeUtc(value);
            return date.Year is >= 2000 and <= 2100;
        }
        catch
        {
            return false;
        }
    }

    private static string Rot13(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (c is >= 'a' and <= 'z')
                chars[i] = (char)('a' + (c - 'a' + 13) % 26);
            else if (c is >= 'A' and <= 'Z')
                chars[i] = (char)('A' + (c - 'A' + 13) % 26);
        }
        return new string(chars);
    }

    private static bool IsStrongDirectoryBrand(string token) =>
        token is "aimwarik" or "aimware" or "oxware" or "interium" or "exloader" or
            "guidedhacking" or "ogcheat" or "hppv4" or "hppv6";

    private static string Sanitize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Take(24).ToArray());

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [DllImport("advapi32.dll")]
    private static extern int RegQueryInfoKey(
        IntPtr hKey,
        IntPtr lpClass,
        IntPtr lpcchClass,
        IntPtr lpReserved,
        IntPtr lpcSubKeys,
        IntPtr lpcbMaxSubKeyLen,
        IntPtr lpcbMaxClassLen,
        IntPtr lpcValues,
        IntPtr lpcbMaxValueNameLen,
        IntPtr lpcbMaxValueLen,
        IntPtr lpcbSecurityDescriptor,
        out FILETIME lpftLastWriteTime);
}
