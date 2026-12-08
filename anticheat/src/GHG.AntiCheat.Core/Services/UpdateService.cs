using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GHG.AntiCheat.Core.Configuration;
using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class UpdateService
{
    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private readonly AppSettings _settings;

    public UpdateService(AppSettings settings)
    {
        _settings = settings;
        CleanupOldFiles();
    }

    /// <summary>
    /// Borra el .old que deja el actualizador y descargas viejas.
    /// Se llama al iniciar la app; si el archivo está bloqueado, el
    /// próximo arranque lo vuelve a intentar.
    /// </summary>
    public static void CleanupOldFiles()
    {
        try
        {
            var current = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(current))
            {
                var oldPath = current + ".old";
                if (File.Exists(oldPath))
                {
                    try
                    {
                        File.Delete(oldPath);
                        AppLogger.Info("update", $"Versión anterior eliminada: {oldPath}");
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Warn("update", $"No se pudo borrar {oldPath}", ex);
                    }
                }
            }

            if (Directory.Exists(AppPaths.Updates))
            {
                foreach (var file in Directory.EnumerateFiles(AppPaths.Updates, "GHG-AntiCheat-*.exe"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-7))
                            File.Delete(file);
                    }
                    catch
                    {
                        // Archivo en uso: se limpia en otro arranque.
                    }
                }
            }
        }
        catch
        {
            // La limpieza no debe impedir el arranque.
        }
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.UpdateManifestUrl))
            return new UpdateCheckResult { Message = "Manifiesto de actualización no configurado." };

        try
        {
            using var response = await HttpClient.GetAsync(_settings.UpdateManifestUrl, token);
            if (!response.IsSuccessStatusCode)
                return new UpdateCheckResult { Message = $"No se pudo consultar la versión ({ (int)response.StatusCode })." };

            var json = await response.Content.ReadAsStringAsync(token);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.TryGetProperty("release", out var releaseElement))
                root = releaseElement;

            var manifest = JsonSerializer.Deserialize<ReleaseManifest>(root.GetRawText(), AppSettings.JsonOptions);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version))
                return new UpdateCheckResult { Message = "El manifiesto de versión no es válido." };

            if (manifest.Url is not null && Uri.TryCreate(manifest.Url, UriKind.Relative, out _))
            {
                if (Uri.TryCreate(_settings.UpdateManifestUrl, UriKind.Absolute, out var manifestUri))
                    manifest.Url = new Uri(manifestUri, manifest.Url).ToString();
            }

            var available = manifest.IsNewerThan(_settings.ClientVersion);
            return new UpdateCheckResult
            {
                UpdateAvailable = available,
                Manifest = manifest,
                Message = available
                    ? $"Nueva versión disponible: v{manifest.Version}"
                    : $"Estás al día (v{_settings.ClientVersion})."
            };
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult { Message = "La consulta de actualización expiró." };
        }
        catch (Exception ex)
        {
            AppLogger.Warn("update", "No se pudo consultar actualizaciones", ex);
            return new UpdateCheckResult { Message = "No se pudo consultar el servidor de actualizaciones." };
        }
    }

    public async Task<string> DownloadAsync(ReleaseManifest manifest, IProgress<double>? progress = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(manifest.Url))
            throw new InvalidOperationException("La actualización no tiene URL.");

        if (string.IsNullOrWhiteSpace(manifest.Sha256))
            throw new InvalidOperationException("La actualización no incluye hash SHA-256; se rechazó por seguridad.");

        if (!Uri.TryCreate(manifest.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("La URL de actualización no es válida.");

        AppPaths.EnsureCreated();
        var safeVersion = string.Concat(manifest.Version.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));
        var destination = Path.Combine(AppPaths.Updates, $"GHG-AntiCheat-{safeVersion}.exe");

        using var response = await HttpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? manifest.Size;
        await using (var source = await response.Content.ReadAsStreamAsync(token))
        await using (var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true))
        {
            var buffer = new byte[1 << 16];
            long copied = 0;
            int read;

            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), token);
                copied += read;

                if (total > 0)
                    progress?.Report((double)copied / total);
            }
        }

        var actualHash = await ComputeHashAsync(destination, token);
        if (!string.Equals(actualHash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(destination); } catch { /* ignore */ }
            throw new InvalidOperationException("El hash SHA-256 del instalador no coincide. Actualización cancelada.");
        }

        progress?.Report(1);
        return destination;
    }

    public bool LaunchUpdater(string downloadedExe)
    {
        try
        {
            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe))
                return false;

            var scriptPath = Path.Combine(Path.GetTempPath(), $"ghg-update-{Guid.NewGuid():N}.cmd");
            var escape = (string value) => value.Replace("\"", "\"\"");

            var script = $"""
@echo off
setlocal
timeout /t 2 /nobreak >nul
taskkill /f /pid {Environment.ProcessId} >nul 2>&1
:retry
move /y "{escape(currentExe)}" "{escape(currentExe)}.old" >nul 2>&1
if errorlevel 1 (
  timeout /t 1 /nobreak >nul
  goto retry
)
move /y "{escape(downloadedExe)}" "{escape(currentExe)}" >nul 2>&1
if errorlevel 1 (
  move /y "{escape(currentExe)}.old" "{escape(currentExe)}" >nul 2>&1
  if exist "{escape(currentExe)}" (
    start "" "{escape(currentExe)}"
  ) else (
    start "" "{escape(currentExe)}.old"
  )
) else (
  start "" "{escape(currentExe)}"
  timeout /t 2 /nobreak >nul
  del /f /q "{escape(currentExe)}.old" >nul 2>&1
  if exist "{escape(currentExe)}.old" (
    timeout /t 2 /nobreak >nul
    del /f /q "{escape(currentExe)}.old" >nul 2>&1
  )
)
timeout /t 1 /nobreak >nul
del "%~f0" >nul 2>&1
""";

            File.WriteAllText(scriptPath, script);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            AppLogger.Info("update", $"Actualizador lanzado: {downloadedExe}");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("update", "No se pudo lanzar el actualizador", ex);
            return false;
        }
    }

    private static async Task<string> ComputeHashAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true);
        var hash = await SHA256.HashDataAsync(stream, token);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
