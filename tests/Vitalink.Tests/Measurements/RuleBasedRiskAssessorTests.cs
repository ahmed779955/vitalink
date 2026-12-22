using Microsoft.Extensions.Options;
using Vitalink.Application.Risk;
using Vitalink.Domain.Enums;
using Xunit;

namespace Vitalink.Tests.Measurements;

/// <summary>
/// The built-in RuleBased assessor (placeholder until the AI model is wired, docs/04/docs/09).
/// The thresholds below are the demo values shipped in appsettings - UNREVIEWED_DEMO, not medical advice.
/// </summary>
public class RuleBasedRiskAssessorTests
{
    private static RuleBasedRiskAssessor Assessor() => new(Options.Create(new RiskRulesOptions
    {
        ReviewStatus = "UNREVIEWED_DEMO",
        Rules =
        {
            new RiskRuleConfig { Code = "SPO2_LOW", Type = "SpO2", WarningBelow = 92, CriticalBelow = 88 },
            new RiskRuleConfig { Code = "HEART_RATE_HIGH", Type = "HeartRate", WarningAbove = 110, CriticalAbove = 140 },
            new RiskRuleConfig { Code = "TEMPERATURE_HIGH", Type = "Temperature", WarningAbove = 38.0m, CriticalAbove = 39.5m }
        }
    }));

    [Fact]
    public void Normal_values_produce_no_findings()
    {
        var result = Assessor().Assess(new[] { ("SpO2", 97m), ("HeartRate", 80m), ("Temperature", 36.8m) });

        Assert.Equal(RiskLevel.Normal, result.Level);
        Assert.Empty(result.Findings);
        Assert.Equal("rules-v1", result.ModelVersion);
    }

    [Fact]
    public void A_warning_value_produces_the_matching_code()
    {
        var result = Assessor().Assess(new[] { ("SpO2", 90m) });

        Assert.Equal(RiskLevel.Warning, result.Level);
        var finding = Assert.Single(result.Findings);
        Assert.Equal("SPO2_LOW", finding.Code);
        Assert.Equal(RiskLevel.Warning, finding.Level);
    }

    [Fact]
    public void A_critical_value_escalates_the_whole_assessment()
    {
        var result = Assessor().Assess(new[] { ("SpO2", 85m) });

        Assert.Equal(RiskLevel.Critical, result.Level);
        Assert.Equal("SPO2_LOW", Assert.Single(result.Findings).Code);
    }

    [Fact]
    public void The_worst_finding_decides_the_level()
    {
        var result = Assessor().Assess(new[] { ("SpO2", 90m), ("HeartRate", 150m) });

        Assert.Equal(RiskLevel.Critical, result.Level);
        Assert.Equal(2, result.Findings.Count);
        Assert.Contains(result.Findings, f => f.Code == "SPO2_LOW" && f.Level == RiskLevel.Warning);
        Assert.Contains(result.Findings, f => f.Code == "HEART_RATE_HIGH" && f.Level == RiskLevel.Critical);
    }

    [Fact]
    public void Thresholds_are_strict_so_a_value_on_the_line_is_not_a_finding()
    {
        Assert.Equal(RiskLevel.Normal, Assessor().Assess(new[] { ("SpO2", 92m) }).Level);
        Assert.Equal(RiskLevel.Normal, Assessor().Assess(new[] { ("HeartRate", 110m) }).Level);
        Assert.Equal(RiskLevel.Warning, Assessor().Assess(new[] { ("HeartRate", 111m) }).Level);
    }

    [Fact]
    public void Missing_types_simply_produce_no_findings()
    {
        var result = Assessor().Assess(new[] { ("BloodGlucose", 95m) }); // no rule configured for it
        Assert.Equal(RiskLevel.Normal, result.Level);
    }

    [Fact]
    public void Explanation_is_plain_text_for_the_ui()
    {
        var result = Assessor().Assess(new[] { ("SpO2", 85m) });
        Assert.False(string.IsNullOrWhiteSpace(result.Explanation));
        Assert.Contains("SpO2", result.Explanation);
    }
}
