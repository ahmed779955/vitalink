using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

/// <summary>
/// The backend is the single owner of alerts (docs/04). At most ONE open alert per
/// (PatientId, AlertType) - enforced by a filtered unique index, not just by code.
/// </summary>
public class Alert
{
    public Guid AlertId { get; set; } // generated in code
    public int PatientId { get; set; }
    public string AlertType { get; set; } = ""; // finding code: SPO2_LOW, AI_ANOMALY, DEVICE_OFFLINE, ...
    public AlertSeverity Severity { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.Active;
    public string Message { get; set; } = "";   // system-generated English text; the UI renders its own Arabic from AlertType
    public AlertTriggerKind TriggerKind { get; set; } // which path opened the alert (Rule / AI / RuleFallback)
    public int OccurrenceCount { get; set; } = 1;
    public DateTime OpenedAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public int? ResolvedByUserId { get; set; }
    public long? TriggerAssessmentId { get; set; } // first assessment that opened the alert
    public long? LastAssessmentId { get; set; }    // latest matching assessment

    public PatientProfile Patient { get; set; } = null!;
    public RiskAssessment? TriggerAssessment { get; set; }
    public RiskAssessment? LastAssessment { get; set; }
    public ICollection<AlertRecipient> Recipients { get; set; } = new List<AlertRecipient>();
    public ICollection<HardwareCommand> HardwareCommands { get; set; } = new List<HardwareCommand>();
}

// Where the alert came from. RuleFallback means the AI was silent too long and the demo
// rules stepped in (docs/09) - the UI shows that honestly.
public enum AlertTriggerKind { Rule, AiModel, RuleFallback }

public class AlertRecipient
{
    public int Id { get; set; }
    public Guid AlertId { get; set; }
    public int UserId { get; set; }
    public DateTime NotifiedAt { get; set; }
    public DateTime? ReadAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }

    public Alert Alert { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}
