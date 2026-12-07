using GHG.AntiCheat.Core.Infrastructure;
using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class ConfigInspector
{
    private static readonly string[] ConfigFiles =
    {
        @"cstrike\config.cfg",
        @"cstrike\cfg\config.cfg",
        @"cstrike\autoexec.cfg",
        @"cstrike\cfg\autoexec.cfg"
    };

    private static readonly string[] CheatTokens =
    {
        "aimbot", "wallhack", "triggerbot", "multihack", "cheat"
    };

    public List<Finding> Scan(GameInfo game)
    {
        var findings = new List<Finding>();
        if (string.IsNullOrWhiteSpace(game.InstallDirectory)) return findings;

        foreach (var relative in ConfigFiles)
        {
            var path = Path.Combine(game.InstallDirectory!, relative);
            if (!File.Exists(path)) continue;

            try
            {
                var lineNumber = 0;
                foreach (var line in File.ReadLines(path))
                {
                    lineNumber++;
                    if (line.Contains("GHG", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("setinfo \"ghg\"", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var token = CheatTokens.FirstOrDefault(t =>
                        line.Contains(t, StringComparison.OrdinalIgnoreCase));

                    if (token is null) continue;

                    var text = line.Trim();
                    if (text.Length > 160) text = text[..160] + "…";

                    findings.Add(new Finding(
                        "CFG_CHEAT_TOKEN",
                        "Config de CS con términos de cheats",
                        SecurityLevel.Warning,
                        $"{relative}:{lineNumber} · \"{token}\" · {text}"));
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("config", $"No se pudo leer {relative}", ex);
            }
        }

        return findings;
    }
}
