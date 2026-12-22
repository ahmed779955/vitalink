namespace Vitalink.Application.Risk;

/// <summary>
/// DEMONSTRATION risk rules (appsettings "RiskRules", reviewStatus UNREVIEWED_DEMO).
/// Placeholder values for the demo only - NOT clinically validated, supervisor review required.
/// The UI shows that flag and must never present these as medical thresholds.
/// </summary>
public class RiskRulesOptions
{
    public const string SectionName = "RiskRules";
    public string ReviewStatus { get; set; } = "UNREVIEWED_DEMO";
    public List<RiskRuleConfig> Rules { get; set; } = new();
}

public class RiskRuleConfig
{
    public string Code { get; set; } = "";       // finding code, e.g. SPO2_LOW (becomes AlertType)
    public string Type { get; set; } = "";       // measurement type code
    public decimal? WarningBelow { get; set; }
    public decimal? WarningAbove { get; set; }
    public decimal? CriticalBelow { get; set; }
    public decimal? CriticalAbove { get; set; }
}
