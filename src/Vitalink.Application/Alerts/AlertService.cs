using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vitalink.Application.Risk;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;

namespace Vitalink.Application.Alerts;

/// <summary>
/// The alert engine. The BACKEND is the single owner of alerts (docs/04): dedup (one open
/// alert per patient+type, also enforced by the filtered unique index), occurrence counting,
/// escalation, auto-close, cooldown, recipients snapshot, hardware command records.
/// Re-analysis and quality-flagged assessments never touch alerts (docs/09).
/// </summary>
public class AlertService
{
    public const string AiAnomalyAlertType = "AI_ANOMALY";
    public const string DeviceOfflineAlertType = "DEVICE_OFFLINE";

    private readonly IAlertStore _store;
    private readonly AlertPolicyOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<AlertService> _logger;

    public AlertService(IAlertStore store, IOptions<AlertPolicyOptions> options, TimeProvider time, ILogger<AlertService> logger)
    {
        _store = store; _options = options.Value; _time = time; _logger = logger;
    }

    /// <summary>Entry point for a stored assessment. forceTrigger is used by the AI-silence fallback (RuleFallback).</summary>
    public async Task ProcessAssessmentAsync(RiskAssessment assessment, CancellationToken ct, AlertTriggerKind? forceTrigger = null)
    {
        if (assessment.IsReanalysis || assessment.QualityFlag)
            return; // store-only rows never open or update alerts (docs/09)

        // AlertPolicy:Mode decides which source may alert (docs/09).
        var allowed = _options.Mode switch
        {
            AlertPolicyMode.AiPrimary => assessment.Source == AssessmentSource.AiModel,
            AlertPolicyMode.RulesPrimary => assessment.Source == AssessmentSource.RuleBased,
            _ => true
        };
        if (!allowed && forceTrigger != AlertTriggerKind.RuleFallback)
            return;

        var trigger = forceTrigger ?? (assessment.Source == AssessmentSource.AiModel ? AlertTriggerKind.AiModel : AlertTriggerKind.Rule);
        var findings = FindingsOf(assessment);
        var now = _time.GetUtcNow().UtcDateTime;

        if (assessment.RiskLevel == RiskLevel.Normal || findings.Count == 0)
        {
            await AutoCloseIfStableAsync(assessment.PatientId, now, ct);
            return;
        }

        foreach (var finding in findings)
            await ProcessFindingAsync(assessment, finding, trigger, now, ct);
        await _store.SaveChangesAsync(ct);
    }

    private async Task ProcessFindingAsync(RiskAssessment assessment, AssessmentFindingLike finding, AlertTriggerKind trigger, DateTime now, CancellationToken ct)
    {
        var alertType = finding.Code;
        var open = await _store.GetOpenAlertAsync(assessment.PatientId, alertType, ct);

        if (open != null)
        {
            open.LastSeenAt = now;
            open.OccurrenceCount++;
            open.LastAssessmentId = assessment.Id;
            // Escalation: Warning -> Critical on the SAME alert, critical rules fire once (docs/04).
            if (open.Severity == AlertSeverity.Warning && finding.Level == RiskLevel.Critical)
            {
                open.Severity = AlertSeverity.Critical;
                await AddRecipientsAndHardwareAsync(open, AlertSeverity.Critical, now, ct);
            }
            return;
        }

        // Consecutive-readings threshold before opening (Critical: 1, Warning: 2 by default).
        var required = finding.Level == RiskLevel.Critical
            ? _options.ConsecutiveCriticalToOpen
            : _options.ConsecutiveWarningToOpen;
        // The AI-silence fallback must count RULE readings, so it ignores the mode filter:
        // in AiPrimary the AI is silent by definition when this path runs.
        var recentMode = trigger == AlertTriggerKind.RuleFallback ? AlertPolicyMode.Both : _options.Mode;
        var recent = await _store.GetRecentAssessmentsAsync(assessment.PatientId, Math.Max(required, 5), recentMode, ct);
        var consecutive = 0;
        foreach (var r in recent)
        {
            if (FindingsOf(r).Any(f => f.Code == alertType)) consecutive++;
            else break;
        }
        if (consecutive < required) return;

        // Cooldown: recently closed same-type alert reopens only for a HIGHER severity (docs/04).
        var closed = await _store.GetLastClosedAlertAsync(assessment.PatientId, alertType, ct);
        if (closed != null && closed.ResolvedAt != null
            && now < closed.ResolvedAt.Value.AddMinutes(_options.CooldownMinutes)
            && ToSeverity(finding.Level) <= closed.Severity)
            return;

        var alert = new Alert
        {
            AlertId = Guid.NewGuid(),
            PatientId = assessment.PatientId,
            AlertType = alertType,
            Severity = ToSeverity(finding.Level),
            Status = AlertStatus.Active,
            Message = $"{alertType}: {finding.Level} detected",
            TriggerKind = trigger,
            OccurrenceCount = 1,
            OpenedAt = now,
            LastSeenAt = now,
            TriggerAssessmentId = assessment.Id,
            LastAssessmentId = assessment.Id
        };
        _store.AddAlert(alert);
        await AddRecipientsAndHardwareAsync(alert, alert.Severity, now, ct);
        _logger.LogInformation("Alert {AlertType} opened for patient {PatientId} via {Trigger}", alertType, assessment.PatientId, trigger);
    }

    private async Task AutoCloseIfStableAsync(int patientId, DateTime now, CancellationToken ct)
    {
        var openAlerts = await _store.GetOpenAlertsAsync(patientId, ct);
        if (openAlerts.Count == 0) return;
        var n = _options.AutoCloseAfterNormalReadings;
        var recent = await _store.GetRecentAssessmentsAsync(patientId, n, _options.Mode, ct);
        if (recent.Count < n || recent.Any(r => r.RiskLevel != RiskLevel.Normal)) return;

        foreach (var alert in openAlerts)
        {
            alert.Status = AlertStatus.AutoClosed;
            alert.ResolvedAt = now;
            await QueueCancelCommandsCoreAsync(alert, now, ct);
        }
    }

    /// <summary>Recipients are chosen by the BACKEND from assignments + consent, snapshotted at creation (docs/04).</summary>
    private async Task AddRecipientsAndHardwareAsync(Alert alert, AlertSeverity severity, DateTime now, CancellationToken ct)
    {
        var userIds = await _store.ResolveRecipientUserIdsAsync(alert.PatientId, severity, ct);
        foreach (var userId in userIds)
        {
            if (alert.Recipients.Any(r => r.UserId == userId)) continue; // escalation adds only missing recipients
            _store.AddRecipient(new AlertRecipient { AlertId = alert.AlertId, UserId = userId, NotifiedAt = now });
        }

        if (severity == AlertSeverity.Critical)
        {
            var devices = await _store.GetPatientDevicesAsync(alert.PatientId, ct);
            foreach (var device in devices)
            {
                if (await _store.HasLiveCommandAsync(alert.AlertId, device.Id, HardwareCommandType.ActivateAlert, ct)) continue;
                var commandId = Guid.NewGuid();
                _store.AddHardwareCommand(new HardwareCommand
                {
                    CommandId = commandId,
                    AlertId = alert.AlertId,
                    PatientId = alert.PatientId,
                    DeviceId = device.Id,
                    CommandType = HardwareCommandType.ActivateAlert,
                    Status = HardwareCommandStatus.Pending, // nothing publishes before the MQTT phase
                    CommandPayload = JsonSerializer.Serialize(new
                    {
                        schemaVersion = 1, commandId, alertId = alert.AlertId, type = "ActivateAlert",
                        severity = "Critical", issuedAtUtc = now, expiresAtUtc = now.AddSeconds(60),
                        actions = new { led = true, vibration = true, durationSec = 30 }
                    }),
                    CreatedAt = now,
                    ExpiresAt = now.AddSeconds(60),
                    AttemptCount = 0
                });
            }
        }
    }

    /// <summary>Used by the resolve endpoint: queues CancelAlert for live device commands.</summary>
    public Task QueueCancelCommandsAsync(Alert alert, CancellationToken ct) =>
        QueueCancelCommandsCoreAsync(alert, _time.GetUtcNow().UtcDateTime, ct);

    private async Task QueueCancelCommandsCoreAsync(Alert alert, DateTime now, CancellationToken ct)
    {
        var devices = await _store.GetPatientDevicesAsync(alert.PatientId, ct);
        foreach (var device in devices)
        {
            if (!await _store.HasLiveCommandAsync(alert.AlertId, device.Id, HardwareCommandType.ActivateAlert, ct)) continue;
            if (await _store.HasLiveCommandAsync(alert.AlertId, device.Id, HardwareCommandType.CancelAlert, ct)) continue;
            var commandId = Guid.NewGuid();
            _store.AddHardwareCommand(new HardwareCommand
            {
                CommandId = commandId, AlertId = alert.AlertId, PatientId = alert.PatientId, DeviceId = device.Id,
                CommandType = HardwareCommandType.CancelAlert, Status = HardwareCommandStatus.Pending,
                CommandPayload = JsonSerializer.Serialize(new
                {
                    schemaVersion = 1, commandId, alertId = alert.AlertId, type = "CancelAlert",
                    issuedAtUtc = now, expiresAtUtc = now.AddSeconds(60),
                    actions = new { led = false, vibration = false, durationSec = 0 }
                }),
                CreatedAt = now, ExpiresAt = now.AddSeconds(60), AttemptCount = 0
            });
        }
    }

    /// <summary>DeviceConnectivityService uses this for DEVICE_OFFLINE (Warning rules apply).</summary>
    public async Task ProcessDeviceOfflineAsync(int patientId, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var open = await _store.GetOpenAlertAsync(patientId, DeviceOfflineAlertType, ct);
        if (open != null) { open.LastSeenAt = now; open.OccurrenceCount++; await _store.SaveChangesAsync(ct); return; }
        var alert = new Alert
        {
            AlertId = Guid.NewGuid(), PatientId = patientId, AlertType = DeviceOfflineAlertType,
            Severity = AlertSeverity.Warning, Status = AlertStatus.Active,
            Message = "DEVICE_OFFLINE: device stopped sending data", TriggerKind = AlertTriggerKind.Rule,
            OccurrenceCount = 1, OpenedAt = now, LastSeenAt = now
        };
        _store.AddAlert(alert);
        await AddRecipientsAndHardwareAsync(alert, AlertSeverity.Warning, now, ct);
        await _store.SaveChangesAsync(ct);
    }

    public async Task ProcessDeviceBackOnlineAsync(int patientId, CancellationToken ct)
    {
        var open = await _store.GetOpenAlertAsync(patientId, DeviceOfflineAlertType, ct);
        if (open == null) return;
        open.Status = AlertStatus.AutoClosed;
        open.ResolvedAt = _time.GetUtcNow().UtcDateTime;
        await _store.SaveChangesAsync(ct);
    }

    private record AssessmentFindingLike(string Code, RiskLevel Level);

    private static List<AssessmentFindingLike> FindingsOf(RiskAssessment assessment)
    {
        // AI findings collapse into ONE code (docs/09); rule findings keep their own codes.
        if (assessment.Source == AssessmentSource.AiModel)
            return assessment.RiskLevel == RiskLevel.Normal
                ? new()
                : new() { new(AiAnomalyAlertType, assessment.RiskLevel) };
        try
        {
            // findings are stored as [{code, level}] so each finding keeps its own severity
            using var doc = JsonDocument.Parse(assessment.FindingsJson);
            var list = new List<AssessmentFindingLike>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var code = el.GetProperty("code").GetString()!;
                var level = Enum.Parse<RiskLevel>(el.GetProperty("level").GetString()!);
                list.Add(new(code, level));
            }
            return list;
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static AlertSeverity ToSeverity(RiskLevel level) =>
        level == RiskLevel.Critical ? AlertSeverity.Critical : AlertSeverity.Warning;
}
