namespace Vitalink.Application.Alerts;

public enum AlertPolicyMode { AiPrimary, RulesPrimary, Both }

/// <summary>Alert policy (docs/04 + docs/09). All values configurable; these are the defaults.</summary>
public class AlertPolicyOptions
{
    public const string SectionName = "AlertPolicy";
    public AlertPolicyMode Mode { get; set; } = AlertPolicyMode.AiPrimary;
    public int ConsecutiveCriticalToOpen { get; set; } = 1;
    public int ConsecutiveWarningToOpen { get; set; } = 2;
    public int AutoCloseAfterNormalReadings { get; set; } = 5;
    public int CooldownMinutes { get; set; } = 5;
    public int AiSilenceFallbackSeconds { get; set; } = 60; // 0 = off
}
