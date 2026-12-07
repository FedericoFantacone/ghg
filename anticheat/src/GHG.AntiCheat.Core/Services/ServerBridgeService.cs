using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

/*
 * Puente con el plugin AMXX del servidor.
 *
 * El plugin no puede hablar con la app directamente: solo puede ejecutar
 * comandos en la consola del jugador. La app escribe un .cfg en la carpeta
 * de Counter-Strike que define un alias con el comando que el servidor
 * registró. El plugin hace `exec ghg_verify.cfg`; si el cfg existe, el alias
 * se ejecuta y el cliente envía `ghg_verify` al servidor.
 *
 * Sin la app, el cfg no existe, el comando nunca llega y el jugador no
 * verifica. Es una comprobación de presencia, no una atestación segura.
 */
public sealed class ServerBridgeService
{
    public const string ConfigFileName = "ghg_verify.cfg";
    public const string CommandName = "ghg_verify";

    private const string ConfigContent =
        "// GHG AntiCheat · verificacion de presencia (generado por la app)\n" +
        "alias ghg_verify_now \"" + CommandName + "\"\n" +
        "ghg_verify_now\n";

    private string? _lastPath;

    public bool EnsureVerificationFile(GameInfo game)
    {
        if (!game.Found) return false;

        var path = ResolveConfigPath(game);
        if (string.IsNullOrWhiteSpace(path)) return false;

        _lastPath = path;

        try
        {
            var existing = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
            if (string.Equals(existing, ConfigContent, StringComparison.Ordinal))
                return true;

            File.WriteAllText(path, ConfigContent);
            AppLogger.Info("server-plugin", $"Archivo de verificacion escrito: {path}");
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
        if (string.IsNullOrWhiteSpace(_lastPath)) return;

        try
        {
            if (File.Exists(_lastPath))
            {
                File.Delete(_lastPath);
                AppLogger.Info("server-plugin", $"Archivo de verificacion eliminado: {_lastPath}");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Warn("server-plugin", "No se pudo eliminar el archivo de verificacion", ex);
        }
        finally
        {
            _lastPath = null;
        }
    }

    private static string? ResolveConfigPath(GameInfo game)
    {
        var root = game.InstallDirectory;
        if (string.IsNullOrWhiteSpace(root)) return null;

        // El mod puede llamarse cstrike (Steam y la mayoria de los packs).
        var cstrike = Path.Combine(root, "cstrike");
        if (Directory.Exists(cstrike))
            return Path.Combine(cstrike, ConfigFileName);

        // En algunos packs No-Steam el mod esta en la raiz.
        if (File.Exists(Path.Combine(root, "config.cfg")) ||
            File.Exists(Path.Combine(root, "liblist.gam")))
            return Path.Combine(root, ConfigFileName);

        return Path.Combine(cstrike, ConfigFileName);
    }
}
