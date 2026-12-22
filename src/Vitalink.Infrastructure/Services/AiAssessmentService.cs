using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vitalink.Application.Ai;
using Vitalink.Application.Alerts;
using Vitalink.Application.Common;
using Vitalink.Application.Risk;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// The AI assessment path (docs/09). If the reading is not stored yet it goes through the SAME
/// ingestion pipeline as POST /api/measurements (so the RuleBased assessment and the device
/// link are still produced), then the AI verdict is stored and - unless it is a re-analysis or
/// quality-flagged - handed to the alert engine, where it collapses into ONE `AI_ANOMALY` alert.
/// </summary>
public class AiAssessmentService
{
    private readonly VitalinkDbContext _db;
    private readonly IngestionService _ingestion;
    private readonly AlertService _alerts;
    private readonly TimeProvider _time;
    private readonly ILogger<AiAssessmentService> _logger;

    public AiAssessmentService(VitalinkDbContext db, IngestionService ingestion, AlertService alerts,
        TimeProvider time, ILogger<AiAssessmentService> logger)
    {
        _db = db; _ingestion = ingestion; _alerts = alerts; _time = time; _logger = logger;
    }

    public async Task<(AiAssessmentResponse response, bool created)> HandleAsync(AiAssessmentRequest req, CancellationToken ct)
    {
        var payload = req.Assessment ?? throw ServiceException.Validation(new Dictionary<string, string[]>
        {
            ["assessment"] = new[] { "assessment is required" }
        });
        if (string.IsNullOrWhiteSpace(payload.ModelVersion))
            throw ServiceException.Validation(new Dictionary<string, string[]>
            {
                ["assessment.modelVersion"] = new[] { "modelVersion is required" }
            });
        if (!Enum.TryParse<RiskLevel>(payload.RiskLevel, ignoreCase: true, out var level))
            throw ServiceException.Validation(new Dictionary<string, string[]>
            {
                ["assessment.riskLevel"] = new[] { "riskLevel must be Normal, Warning or Critical" }
            });

        var measurement = await _db.Measurements.FirstOrDefaultAsync(m => m.EventId == req.EventId, ct);
        if (measurement == null)
        {
            if (req.Measurement == null)
                throw new ServiceException(404, "MEASUREMENT_NOT_FOUND",
                    "No stored measurement for this eventId and no measurement supplied");
            if (req.Measurement.EventId != req.EventId)
                throw ServiceException.Validation(new Dictionary<string, string[]>
                {
                    ["measurement.eventId"] = new[] { "must match the eventId of the request" }
                });

            // Same pipeline as normal ingestion (validation, unit conversion, device link, RuleBased assessment).
            var (outcome, ingested) = await _ingestion.IngestAsync(req.Measurement, ct);
            measurement = ingested;
            _logger.LogInformation("AI request ingested new measurement {MeasurementId} (duplicate={Duplicate})",
                outcome.MeasurementId, outcome.Duplicate);
        }

        var version = payload.ModelVersion.Trim();
        var existing = await _db.RiskAssessments.AsNoTracking().FirstOrDefaultAsync(r =>
            r.MeasurementId == measurement.Id && r.Source == AssessmentSource.AiModel && r.ModelVersion == version, ct);
        if (existing != null)
        {
            // Idempotent retry: no side effects, no alert churn (docs/09).
            return (new AiAssessmentResponse(existing.Id, measurement.Id, req.EventId,
                existing.RiskLevel.ToString(), true, null), false);
        }

        var findings = level == RiskLevel.Normal
            ? new List<AssessmentFinding>()
            : new List<AssessmentFinding> { new(AlertService.AiAnomalyAlertType, level, "AI model flagged this reading") };
        var result = new AssessmentResult(level, findings, payload.Explanation ?? "AI assessment", version);

        var assessment = await _ingestion.StoreAssessmentAsync(measurement, result, ct,
            AssessmentSource.AiModel,
            modelVersion: version,
            riskScore: payload.RiskScore,
            confidenceScore: payload.ConfidenceScore,
            explanationOverride: payload.Explanation,
            qualityFlag: payload.QualityFlag ?? false,
            isReanalysis: req.IsReanalysis);

        await _alerts.ProcessAssessmentAsync(assessment, ct);

        var alertId = await _db.Alerts.AsNoTracking()
            .Where(a => a.LastAssessmentId == assessment.Id || a.TriggerAssessmentId == assessment.Id)
            .OrderByDescending(a => a.OpenedAt)
            .Select(a => (Guid?)a.AlertId)
            .FirstOrDefaultAsync(ct);

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Stored AI assessment {AssessmentId} ({Version}) level {Level}",
            assessment.Id, version, level);

        return (new AiAssessmentResponse(assessment.Id, measurement.Id, req.EventId, level.ToString(), false, alertId), true);
    }
}
