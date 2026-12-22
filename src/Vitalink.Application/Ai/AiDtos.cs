using System.ComponentModel.DataAnnotations;
using Vitalink.Application.Measurements;

namespace Vitalink.Application.Ai;

/// <summary>
/// The AI service's verdict for one measurement (docs/09). Scores are stored exactly as sent;
/// the backend never invents or interprets them, and no accuracy is claimed anywhere.
/// </summary>
public record AiAssessmentPayload(
    [property: Required] string ModelVersion,
    [property: Required] string RiskLevel,
    decimal? RiskScore,
    decimal? ConfidenceScore,
    string? Explanation,
    DateTime? AssessedAtUtc,
    bool? QualityFlag);

public record AiAssessmentRequest(
    [property: Required] Guid EventId,
    bool IsReanalysis,
    IngestMeasurementRequest? Measurement,
    [property: Required] AiAssessmentPayload Assessment);

public record AiAssessmentResponse(
    long AssessmentId, long MeasurementId, Guid EventId, string RiskLevel,
    bool Duplicate, Guid? AlertId);
