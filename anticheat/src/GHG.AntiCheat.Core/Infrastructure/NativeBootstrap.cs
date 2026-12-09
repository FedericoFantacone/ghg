namespace GHG.AntiCheat.Core.Infrastructure;

/// <summary>
/// Extrae una sola vez el módulo nativo embebido en el ejecutable. Así el
/// instalador portable puede ser un único .exe aunque la inyección requiera
/// una DLL de 32 bits en disco.
/// </summary>
public static class NativeBootstrap
{
    private static readonly object Sync = new();

    public static string? EnsureClientModule(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;

        lock (Sync)
        {
            try
            {
                var directory = Path.Combine(AppPaths.Cache, "native");
                var destination = Path.Combine(directory, fileName);

                using var stream = EmbeddedAssets.Open(fileName);
                if (stream is null)
                {
                    return File.Exists(destination) && new FileInfo(destination).Length > 0
                        ? destination
                        : null;
                }

                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var embedded = buffer.ToArray();

                if (File.Exists(destination))
                {
                    try
                    {
                        var existing = File.ReadAllBytes(destination);
                        if (existing.AsSpan().SequenceEqual(embedded))
                            return destination;
                    }
                    catch
                    {
                        // Si no se puede leer, se intenta reemplazar igual.
                    }
                }

                Directory.CreateDirectory(directory);
                var temp = destination + ".tmp";

                using (var target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    target.Write(embedded, 0, embedded.Length);
                }

                try
                {
                    File.Move(temp, destination, true);
                    AppLogger.Info("native", $"Módulo nativo actualizado en {destination}");
                    return destination;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // La DLL puede estar cargada por el juego en este momento.
                    // Se conserva la existente y se reintenta en el próximo inicio.
                    try { File.Delete(temp); } catch { /* best effort */ }
                    AppLogger.Warn("native", "No se pudo actualizar el módulo nativo (¿juego abierto?)", ex);
                    return File.Exists(destination) && new FileInfo(destination).Length > 0
                        ? destination
                        : null;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("native", $"No se pudo extraer {fileName}", ex);
                return null;
            }
        }
    }
}
