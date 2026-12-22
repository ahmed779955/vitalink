using Vitalink.Domain.Enums;

namespace Vitalink.Application.Risk;

public record AssessmentFinding(string Code, RiskLevel Level, string Detail);

public record AssessmentResult(
    RiskLevel Level,
    IReadOnlyList<AssessmentFinding> Findings,
    string Explanation,
    string ModelVersion);

/// <summary>
/// One assessor = one analysis source. The built-in RuleBased assessor is the placeholder
/// until the team's AI model arrives; the AI path writes assessments through the AI endpoint.
/// Replaceable without touching ingestion or alerts (interface boundary).
/// </summary>
public interface IRiskAssessor
{
    AssessmentSource Source { get; }
    AssessmentResult Assess(IReadOnlyList<(string Type, decimal Value)> values);
}
