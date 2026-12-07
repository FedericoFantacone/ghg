using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ServerBridgeService
{
    public const string ConfigLine = "setinfo \"ghg\" \"1\"";
    public const string Marker = "// GHG AntiCheat - verificacion de presencia";

    private readonly List<string> _writtenPaths = new();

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
            if (!_writtenPaths.Contains(path)) _writtenPaths.Add(path);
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
        foreach (var path in _writtenPaths.ToList())
        {
            try
            {
                if (File.Exists(path))
                {
                    var lines = File.ReadAllLines(path).ToList();
                    lines.RemoveAll(l => l.Contains(Marker) || l.Contains("setinfo \"ghg\""));
                    File.WriteAllLines(path, lines);
                    AppLogger.Info("server-plugin", $"Verificacion eliminada de: {path}");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("server-plugin", $"No se pudo eliminar la verificacion de {path}", ex);
            }
        }
        _writtenPaths.Clear();
    }
}
