using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class SecurityEngine
{
    private static readonly HashSet<string> ConfirmedInjectionCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "MEM_MANUAL_MAP",
        "MEM_IAT_HOOK",
        "MEM_DEBUGGER",
        "MEM_HW_BREAKPOINT",
        "MEM_UNBACKED_THREAD"
    };

    public SecurityAssessment Evaluate(IEnumerable<Finding> findings)
    {
        var deduplicated = new Dictionary<string, Finding>(StringComparer.OrdinalIgnoreCase);

        foreach (var finding in findings)
        {
            // Para el usuario solo existen CLEAN y DETECTED. Las inyecciones
            // confirmadas y los nombres de cheats se elevan a DETECTED.
            if (finding.Level == SecurityLevel.Suspicious &&
                (ConfirmedInjectionCodes.Contains(finding.Code) ||
                 finding.Code.StartsWith("MODULE_", StringComparison.OrdinalIgnoreCase) ||
                 finding.Code.StartsWith("PROC_", StringComparison.OrdinalIgnoreCase)))
            {
                finding.Level = SecurityLevel.Detected;
            }

            var key = $"{finding.Code}|{finding.Detail}";
            if (!deduplicated.TryGetValue(key, out var existing) || finding.Level > existing.Level)
                deduplicated[key] = finding;
        }

        var list = deduplicated.Values
            .OrderByDescending(f => f.Level)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var detected = list.Count(f => f.Level == SecurityLevel.Detected);
        var level = detected > 0 ? SecurityLevel.Detected : SecurityLevel.Clean;
        var score = detected > 0 ? Math.Clamp(100 - detected * 40, 0, 35) : 100;

        return new SecurityAssessment
        {
            Level = level,
            Score = score,
            Summary = level == SecurityLevel.Detected
                ? "Detección confirmada"
                : "Sistema limpio · protegido",
            Findings = list
        };
    }

    public IReadOnlyList<DetectionEvent> ToEvents(SecurityAssessment assessment, int max = 10)
    {
        return assessment.Findings
            .Where(f => f.Level == SecurityLevel.Detected)
            .Take(max)
            .Select(f => new DetectionEvent
            {
                Severity = EventSeverity.Critical,
                Category = f.Code,
                Message = f.Title,
                Detail = f.Detail
            })
            .ToList();
    }
}
