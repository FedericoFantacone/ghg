using System.Security.Cryptography;
using System.Text.Json;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class FileIntegrityResult
{
    public int CheckedFiles { get; set; }
    public int Failures { get; set; }
    public bool BaselineCreated { get; set; }
    public DateTimeOffset? BaselineDate { get; set; }
    public List<Finding> Findings { get; } = new();
}

public sealed class FileIntegrityService
{
    private static readonly string[] CoreFiles =
    {
        "hl.exe",
        "hw.dll",
        "sw.dll",
        "d3d.dll",
        "cstrike/cl_dlls/client.dll",
        "cstrike/cl_dlls/GameUI.dll",
        "cstrike/dlls/mp.dll",
        "cstrike/liblist.gam"
    };

    private static readonly string[] AllowedClientDlls = { "client.dll", "gameui.dll" };
    private static readonly string[] AllowedServerDlls = { "mp.dll" };

    private static readonly TimeSpan FullHashInterval = TimeSpan.FromMinutes(10);

    private readonly object _lock = new();
    private readonly string _baselineFile;
    private readonly Dictionary<string, HashCacheEntry> _hashCache =
        new(StringComparer.OrdinalIgnoreCase);
    private BaselineFile _baseline = new();
    private bool _loaded;
    private DateTimeOffset _lastFullHash = DateTimeOffset.MinValue;

    public FileIntegrityService(string? baselineFile = null)
    {
        _baselineFile = baselineFile ?? AppPaths.BaselineFile;
    }

    public FileIntegrityResult Scan(GameInfo game, bool allowBaseline)
    {
        var result = new FileIntegrityResult();
        if (!game.Found || string.IsNullOrWhiteSpace(game.InstallDirectory))
            return result;

        var installDirectory = game.InstallDirectory!;
        if (!Directory.Exists(installDirectory)) return result;

        EnsureBaselineLoaded();
        var key = NormalizePath(installDirectory);

        // Rehash completo cada 10 minutos; entre medio se reutiliza el hash si
        // el tamaño y la fecha de modificación no cambiaron. Esto evita leer
        // decenas de MB del disco en cada escaneo profundo.
        var fullHashDue = _lastFullHash == DateTimeOffset.MinValue ||
                          DateTimeOffset.Now - _lastFullHash >= FullHashInterval;
        if (fullHashDue) _lastFullHash = DateTimeOffset.Now;

        Dictionary<string, string>? reference = null;
        var bundled = LoadBundledManifest();
        if (bundled is not null && bundled.Files.Count > 0)
        {
            reference = bundled.Files.ToDictionary(
                pair => pair.Key.Replace('/', Path.DirectorySeparatorChar),
                pair => pair.Value,
                StringComparer.OrdinalIgnoreCase);
        }

        BaselineEntry? localEntry = null;
        lock (_lock)
        {
            _baseline.Installs.TryGetValue(key, out localEntry);
        }

        if (reference is null && localEntry is null && allowBaseline)
        {
            localEntry = CreateBaseline(installDirectory, key);
            result.BaselineCreated = true;
            result.BaselineDate = DateTimeOffset.Now;

            result.Findings.Add(new Finding(
                "FILE_BASELINE",
                "Línea base de archivos creada",
                SecurityLevel.Clean,
                "Se registraron los hashes SHA-256 de los archivos principales para futuras comparaciones."));
        }

        if (reference is null && localEntry is not null)
        {
            reference = localEntry.Files;
            result.BaselineDate = localEntry.CreatedAt;
        }

        if (reference is null)
        {
            result.Findings.Add(new Finding(
                "FILE_NO_BASELINE",
                "Sin referencia de integridad",
                SecurityLevel.Warning,
                "No hay hashes de referencia para esta instalación. Se creará una línea base cuando el análisis esté limpio."));
            ScanExtraDlls(installDirectory, result);
            return result;
        }

        foreach (var relative in reference.Keys)
        {
            var path = Path.Combine(installDirectory, relative);
            if (!File.Exists(path))
            {
                result.Failures++;
                result.Findings.Add(new Finding(
                    "FILE_MISSING",
                    "Archivo del juego ausente",
                    SecurityLevel.Suspicious,
                    $"{relative} figuraba en la referencia y ya no existe."));
                continue;
            }

            try
            {
                var hash = GetHash(path, fullHashDue);
                result.CheckedFiles++;

                if (!string.Equals(hash, reference[relative], StringComparison.OrdinalIgnoreCase))
                {
                    result.Failures++;
                    result.Findings.Add(new Finding(
                        "FILE_MODIFIED",
                        "Archivo del juego modificado",
                        SecurityLevel.Suspicious,
                        $"{relative} no coincide con el hash de referencia."));
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("integrity", $"No se pudo leer {relative}", ex);
            }
        }

        ScanExtraDlls(installDirectory, result);
        return result;
    }

    private BaselineEntry CreateBaseline(string installDirectory, string key)
    {
        var entry = new BaselineEntry
        {
            CreatedAt = DateTimeOffset.Now,
            Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        };

        foreach (var relative in CoreFiles)
        {
            var path = Path.Combine(installDirectory, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) continue;

            try
            {
                var hash = ComputeHash(path);
                entry.Files[relative.Replace('/', Path.DirectorySeparatorChar)] = hash;
                CacheHash(path, hash);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("integrity", $"No se pudo hashear {relative}", ex);
            }
        }

        lock (_lock)
        {
            _baseline.Installs[key] = entry;
            SaveBaseline();
        }

        return entry;
    }

    private static void ScanExtraDlls(string installDirectory, FileIntegrityResult result)
    {
        CheckDirectory(Path.Combine(installDirectory, "cstrike", "cl_dlls"), AllowedClientDlls, "cl_dlls", result);
        CheckDirectory(Path.Combine(installDirectory, "cstrike", "dlls"), AllowedServerDlls, "dlls", result);
        ScanCheatFiles(installDirectory, result);
    }

    private static void ScanCheatFiles(string installDirectory, FileIntegrityResult result)
    {
        foreach (var directory in new[] { installDirectory, Path.Combine(installDirectory, "cstrike") })
        {
            if (!Directory.Exists(directory)) continue;

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    var extension = Path.GetExtension(file).ToLowerInvariant();
                    if (extension is not ".dll" and not ".exe" and not ".asi") continue;

                    var name = Path.GetFileName(file);
                    var match = CheatSignatures.Match(name);
                    if (match is null) continue;

                    result.Findings.Add(new Finding(
                        "FILE_CHEAT_NAME",
                        "Archivo con nombre de cheat en el juego",
                        match.Value.Strong ? SecurityLevel.Detected : SecurityLevel.Suspicious,
                        $"{name} · {directory} · firma: {match.Value.Token}"));
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("integrity", $"No se pudo revisar archivos en {directory}", ex);
            }
        }
    }

    private static void CheckDirectory(string directory, string[] allowed, string label, FileIntegrityResult result)
    {
        if (!Directory.Exists(directory)) return;

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(file);
                if (allowed.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;

                // Un cliente No-Steam agrega DLLs propias. Solo marcamos nombres
                // asociados a cheats; la inyección real se detecta en memoria.
                var match = CheatSignatures.Match(name);
                if (match is null) continue;

                result.Findings.Add(new Finding(
                    "FILE_EXTRA_DLL",
                    "DLL adicional en la carpeta del juego",
                    match.Value.Strong ? SecurityLevel.Detected : SecurityLevel.Suspicious,
                    $"{label}/{name} no forma parte de la instalación estándar · firma: {match.Value.Token}"));
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("integrity", $"No se pudo revisar {label}", ex);
        }
    }



    private string GetHash(string path, bool fullHashDue)
    {
        try
        {
            var info = new FileInfo(path);
            if (!fullHashDue &&
                _hashCache.TryGetValue(path, out var cached) &&
                cached.Length == info.Length &&
                cached.LastWriteUtc == info.LastWriteTimeUtc)
            {
                return cached.Hash;
            }

            var hash = ComputeHash(path);
            _hashCache[path] = new HashCacheEntry(info.Length, info.LastWriteTimeUtc, hash);
            return hash;
        }
        catch
        {
            return ComputeHash(path);
        }
    }

    private void CacheHash(string path, string hash)
    {
        try
        {
            var info = new FileInfo(path);
            _hashCache[path] = new HashCacheEntry(info.Length, info.LastWriteTimeUtc, hash);
        }
        catch
        {
            // Sin caché: se recalculará en el próximo escaneo.
        }
    }

    private static string ComputeHash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    private void EnsureBaselineLoaded()
    {
        lock (_lock)
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                if (!File.Exists(_baselineFile)) return;
                var json = File.ReadAllText(_baselineFile);
                var loaded = JsonSerializer.Deserialize<BaselineFile>(json, AppSettings.JsonOptions);
                if (loaded is not null) _baseline = loaded;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("integrity", "No se pudo cargar la línea base", ex);
            }
        }
    }

    private void SaveBaseline()
    {
        try
        {
            AppPaths.EnsureCreated();
            var json = JsonSerializer.Serialize(_baseline, AppSettings.JsonOptions);
            var temp = _baselineFile + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _baselineFile, true);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("integrity", "No se pudo guardar la línea base", ex);
        }
    }

    private static BundledManifest? LoadBundledManifest()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "integrity-manifest.json");
            var json = File.Exists(path) ? File.ReadAllText(path) : EmbeddedAssets.ReadText("integrity-manifest.json");
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<BundledManifest>(json, AppSettings.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar).ToLowerInvariant(); }
        catch { return path.ToLowerInvariant(); }
    }

    private sealed class BaselineFile
    {
        public Dictionary<string, BaselineEntry> Installs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class BaselineEntry
    {
        public DateTimeOffset CreatedAt { get; set; }
        public Dictionary<string, string> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class BundledManifest
    {
        public string? Reference { get; set; }
        public Dictionary<string, string> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly record struct HashCacheEntry(long Length, DateTime LastWriteUtc, string Hash);
}
