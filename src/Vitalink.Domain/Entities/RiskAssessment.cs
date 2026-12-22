using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

/// <summary>
/// One analysis of one measurement by one source (RuleBased or AiModel) and one model version.
/// Old rows are never overwritten: a re-analysis with a new model version is a new row,
/// which is how the team can compare model versions later. Scores are stored as given by the
/// AI service - their meaning/range belongs to the AI owner; the backend never invents them.
/// </summary>
public class RiskAssessment
{
    public long Id { get; set; }
    public long MeasurementId { get; set; }
    public int PatientId { get; set; } // part of the composite FK (MeasurementId, PatientId) - same-patient integrity
    public AssessmentSource Source { get; set; }
    public string ModelVersion { get; set; } = ""; // "rules-v1" for the built-in assessor, free text from the AI service
    public RiskLevel RiskLevel { get; set; }
    public string FindingsJson { get; set; } = "[]"; // finding codes, e.g. ["SPO2_LOW"]; AI collapses to ["AI_ANOMALY"]
    public decimal? RiskScore { get; set; }
    public decimal? ConfidenceScore { get; set; }
    public string? Explanation { get; set; }        // short text or JSON from the AI service; rendered as plain text only
    public bool QualityFlag { get; set; }           // true = sensor artifact / model error: store only, never alert
    public bool IsReanalysis { get; set; }          // true = historical re-analysis: store only, never alert
    public DateTime AssessedAt { get; set; }

    public Measurement Measurement { get; set; } = null!;
    public PatientProfile Patient { get; set; } = null!;
}
