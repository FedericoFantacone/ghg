using GHG.AntiCheat.Core.Models;

namespace GHG.AntiCheat.Core.Services;

public sealed class SecurityEngine
{
    public SecurityAssessment Evaluate(IEnumerable<Finding> findings)
    {
        var deduplicated = new Dictionary<string, Finding>(StringComparer.OrdinalIgnoreCase);

        foreach (var finding in findings)
        {
            var key = $"{finding.Code}|{finding.Detail}";
            if (!deduplicated.TryGetValue(key, out var existing) || finding.Level > existing.Level)
                deduplicated[key] = finding;
        }

        var list = deduplicated.Values
            .OrderByDescending(f => f.Level)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Info-level findings (permission hints) don't count as security findings.
        var securityFindings = list.Where(f => f.Level > SecurityLevel.Info).ToList();

        var level = securityFindings.Count == 0 ? SecurityLevel.Clean : securityFindings.Max(f => f.Level);
        var warnings = securityFindings.Count(f => f.Level == SecurityLevel.Warning);
        var suspicious = securityFindings.Count(f => f.Level == SecurityLevel.Suspicious);
        var detected = securityFindings.Count(f => f.Level == SecurityLevel.Detected);

        var score = 100 - warnings * 6 - suspicious * 18 - detected * 40;
        score = Math.Clamp(score, 0, 100);

        score = level switch
        {
            SecurityLevel.Detected => Math.Clamp(score, 0, 35),
            SecurityLevel.Suspicious => Math.Clamp(score, 36, 69),
            SecurityLevel.Warning => Math.Clamp(score, 70, 89),
            _ => Math.Clamp(score, 90, 100)
        };

        return new SecurityAssessment
        {
            Level = level,
            Score = score,
            Summary = level switch
            {
                SecurityLevel.Detected => "Modificación prohibida confirmada",
                SecurityLevel.Suspicious => "Indicadores de posible cheat",
                SecurityLevel.Warning => "Elementos que requieren revisión",
                _ => "Sistema limpio · protegido"
            },
            Findings = list
        };
    }

    public IReadOnlyList<DetectionEvent> ToEvents(SecurityAssessment assessment, int max = 10)
    {
        return assessment.Findings
            .Where(f => f.Level > SecurityLevel.Clean)
            .Take(max)
            .Select(f => new DetectionEvent
            {
                Severity = f.Level switch
                {
                    SecurityLevel.Detected => EventSeverity.Critical,
                    SecurityLevel.Suspicious => EventSeverity.Suspicious,
                    SecurityLevel.Warning => EventSeverity.Warning,
                    _ => EventSeverity.Info
                },
                Category = f.Code,
                Message = f.Title,
                Detail = f.Detail
            })
            .ToList();
    }
}
