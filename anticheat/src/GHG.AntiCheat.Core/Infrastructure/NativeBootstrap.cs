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

                if (File.Exists(destination) && new FileInfo(destination).Length > 0)
                    return destination;

                using var stream = EmbeddedAssets.Open(fileName);
                if (stream is null) return null;

                Directory.CreateDirectory(directory);
                var temp = destination + ".tmp";

                using (var target = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.CopyTo(target);
                }

                File.Move(temp, destination, true);
                AppLogger.Info("native", $"Módulo nativo extraído en {destination}");
                return destination;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("native", $"No se pudo extraer {fileName}", ex);
                return null;
            }
        }
    }
}
