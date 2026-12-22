using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vitalink.Application.Alerts;
using Vitalink.Application.Common;
using Vitalink.Application.Measurements;
using Vitalink.Application.Risk;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

public record IngestOutcome(long MeasurementId, bool Duplicate, RiskLevel? RiskLevel, Guid? AlertId);

/// <summary>
/// The ingestion pipeline (docs/05 flow): validate -> device lookup -> idempotency ->
/// store batch -> device heartbeat -> built-in rule assessment -> alert processing,
/// all in one transaction. PatientId ALWAYS comes from the device, never the request body.
/// </summary>
public class IngestionService
{
    private readonly VitalinkDbContext _db;
    private readonly MeasurementValidator _validator;
    private readonly IRiskAssessor _ruleAssessor;
    private readonly AlertService _alerts;
    private readonly TimeProvider _time;
    private readonly ILogger<IngestionService> _logger;

    public IngestionService(VitalinkDbContext db, MeasurementValidator validator,
        IRiskAssessor ruleAssessor, AlertService alerts, TimeProvider time, ILogger<IngestionService> logger)
    {
        _db = db; _validator = validator; _ruleAssessor = ruleAssessor; _alerts = alerts; _time = time; _logger = logger;
    }

    public async Task<(IngestOutcome outcome, Measurement measurement)> IngestAsync(IngestMeasurementRequest req, CancellationToken ct)
    {
        // Case-insensitive so a simulator sending "heartrate" is still understood.
        var typeRows = await _db.MeasurementTypes.AsNoTracking().ToListAsync(ct);
        var types = typeRows.ToDictionary(
            t => t.Code,
            t => new TypeInfo(t.Id, t.Code, t.Unit, t.MinPlausibleValue, t.MaxPlausibleValue),
            StringComparer.OrdinalIgnoreCase);

        var errors = _validator.Validate(req, types, out var converted);
        if (errors.Count > 0)
        {
            var code = errors.Any(e => e.Error.Contains("not supported")) ? "UNIT_NOT_SUPPORTED"
                : errors.Any(e => e.Error.Contains("sensor-sanity")) ? "VALUE_OUT_OF_SENSOR_RANGE"
                : "VALIDATION_FAILED";
            throw new ServiceException(400, code, "Validation failed",
                errors.GroupBy(e => e.Field).ToDictionary(g => g.Key, g => g.Select(e => e.Error).ToArray()));
        }

        var device = await _db.Devices.FirstOrDefaultAsync(d => d.SerialNumber == req.DeviceSerial.Trim(), ct)
            ?? throw new ServiceException(404, "DEVICE_NOT_FOUND", "Unknown device serial");
        if (device.PatientId == null)
            throw new ServiceException(422, "DEVICE_NOT_LINKED", "Device is not linked to a patient");

        var hash = ComputeHash(req);
        var existing = await _db.Measurements.FirstOrDefaultAsync(m => m.EventId == req.EventId, ct);
        if (existing != null)
        {
            if (existing.PayloadHash == hash)
                return (new IngestOutcome(existing.Id, true, null, null), existing); // identical retry: 200, no side effects
            throw new ServiceException(409, "DUPLICATE_EVENT_PAYLOAD_MISMATCH",
                "This eventId was already used with different content");
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var measurement = new Measurement
        {
            EventId = req.EventId,
            DeviceId = device.Id,
            PatientId = device.PatientId.Value,
            Source = Enum.Parse<MeasurementSource>(req.Source ?? "Device"),
            Sequence = req.Sequence,
            MeasuredAt = req.MeasuredAtUtc,
            ReceivedAt = now,
            PayloadHash = hash
        };
        foreach (var (type, value) in converted)
            measurement.Values.Add(new MeasurementValue { MeasurementTypeId = type.Id, Value = value });

        var wasOffline = device.ConnectionStatus == ConnectionStatus.Offline;
        device.LastSeenAt = now;
        device.ConnectionStatus = ConnectionStatus.Online;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        _db.Measurements.Add(measurement);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Race: another request inserted the same EventId first -> treat as duplicate (docs/04).
            var winner = await _db.Measurements.AsNoTracking().FirstAsync(m => m.EventId == req.EventId, ct);
            if (winner.PayloadHash == hash)
                return (new IngestOutcome(winner.Id, true, null, null), winner);
            throw new ServiceException(409, "DUPLICATE_EVENT_PAYLOAD_MISMATCH",
                "This eventId was already used with different content");
        }

        // Built-in rule assessment (informational in AiPrimary mode; the alert policy decides).
        var assessment = _ruleAssessor.Assess(converted.Select(c => (c.Type.Code, c.Value)).ToList());
        var assessmentEntity = await StoreAssessmentAsync(measurement, assessment, ct, source: AssessmentSource.RuleBased);

        await _alerts.ProcessAssessmentAsync(assessmentEntity, ct);
        if (wasOffline) await _alerts.ProcessDeviceBackOnlineAsync(measurement.PatientId, ct);

        // Which alert (if any) this reading opened or refreshed - returned to the caller.
        var alertId = await _db.Alerts.AsNoTracking()
            .Where(a => a.LastAssessmentId == assessmentEntity.Id || a.TriggerAssessmentId == assessmentEntity.Id)
            .OrderByDescending(a => a.OpenedAt)
            .Select(a => (Guid?)a.AlertId)
            .FirstOrDefaultAsync(ct);

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        _logger.LogInformation("Ingested measurement {MeasurementId} for device {DeviceId}", measurement.Id, device.Id);
        return (new IngestOutcome(measurement.Id, false, assessment.Level, alertId), measurement);
    }

    /// <summary>Stores an assessment row; idempotent on (measurement, source, version).</summary>
    public async Task<RiskAssessment> StoreAssessmentAsync(Measurement measurement, AssessmentResult result, CancellationToken ct,
        AssessmentSource source, string? modelVersion = null, decimal? riskScore = null, decimal? confidenceScore = null,
        string? explanationOverride = null, bool qualityFlag = false, bool isReanalysis = false)
    {
        var version = modelVersion ?? result.ModelVersion;
        var existingAssessment = await _db.RiskAssessments.FirstOrDefaultAsync(r =>
            r.MeasurementId == measurement.Id && r.Source == source && r.ModelVersion == version, ct);
        if (existingAssessment != null) return existingAssessment;

        var entity = new RiskAssessment
        {
            MeasurementId = measurement.Id,
            PatientId = measurement.PatientId,
            Source = source,
            ModelVersion = version,
            RiskLevel = result.Level,
            FindingsJson = JsonSerializer.Serialize(result.Findings.Select(f => new { code = f.Code, level = f.Level.ToString() })),
            RiskScore = riskScore,
            ConfidenceScore = confidenceScore,
            Explanation = explanationOverride ?? result.Explanation,
            QualityFlag = qualityFlag,
            IsReanalysis = isReanalysis,
            AssessedAt = _time.GetUtcNow().UtcDateTime
        };
        _db.RiskAssessments.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public static string ComputeHash(IngestMeasurementRequest req)
    {
        var canonical = string.Join("|", new object?[] { req.EventId, req.DeviceSerial?.Trim(), req.MeasuredAtUtc.ToUniversalTime().ToString("O") }
            .Concat(req.Values.OrderBy(v => v.Type, StringComparer.OrdinalIgnoreCase)
                .Select(v => $"{v.Type.ToLowerInvariant()}={v.Value:0.###}{v.Unit.Trim().ToLowerInvariant()}")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sql && (sql.Number == 2601 || sql.Number == 2627);
}
