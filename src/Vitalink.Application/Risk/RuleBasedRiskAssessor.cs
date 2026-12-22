using Microsoft.Extensions.Options;
using Vitalink.Domain.Enums;

namespace Vitalink.Application.Risk;

/// <summary>
/// Applies the UNREVIEWED_DEMO rules to one measurement batch. A reading can match several
/// rules (e.g. low SpO2 AND high heart rate); the assessment level is the worst finding.
/// Missing values simply produce no findings for their type (partial batches are valid).
/// </summary>
public class RuleBasedRiskAssessor : IRiskAssessor
{
    public const string Version = "rules-v1";
    private readonly RiskRulesOptions _options;

    public AssessmentSource Source => AssessmentSource.RuleBased;

    public RuleBasedRiskAssessor(IOptions<RiskRulesOptions> options) => _options = options.Value;

    public AssessmentResult Assess(IReadOnlyList<(string Type, decimal Value)> values)
    {
        var findings = new List<AssessmentFinding>();
        foreach (var (type, value) in values)
        {
            foreach (var rule in _options.Rules.Where(r => string.Equals(r.Type, type, StringComparison.OrdinalIgnoreCase)))
            {
                if (rule.CriticalBelow.HasValue && value < rule.CriticalBelow.Value)
                    findings.Add(new(rule.Code, RiskLevel.Critical, $"{type} {value} < critical {rule.CriticalBelow}"));
                else if (rule.CriticalAbove.HasValue && value > rule.CriticalAbove.Value)
                    findings.Add(new(rule.Code, RiskLevel.Critical, $"{type} {value} > critical {rule.CriticalAbove}"));
                else if (rule.WarningBelow.HasValue && value < rule.WarningBelow.Value)
                    findings.Add(new(rule.Code, RiskLevel.Warning, $"{type} {value} < warning {rule.WarningBelow}"));
                else if (rule.WarningAbove.HasValue && value > rule.WarningAbove.Value)
                    findings.Add(new(rule.Code, RiskLevel.Warning, $"{type} {value} > warning {rule.WarningAbove}"));
            }
        }

        var level = findings.Any(f => f.Level == RiskLevel.Critical) ? RiskLevel.Critical
            : findings.Count > 0 ? RiskLevel.Warning
            : RiskLevel.Normal;

        var explanation = findings.Count == 0
            ? "All values inside the demonstration ranges"
            : string.Join("; ", findings.Select(f => f.Detail));

        return new AssessmentResult(level, findings, explanation, Version);
    }
}
