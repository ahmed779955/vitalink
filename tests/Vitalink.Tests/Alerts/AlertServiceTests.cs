using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Vitalink.Application.Alerts;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Xunit;

namespace Vitalink.Tests.Alerts;

/// <summary>
/// The alert engine without a database (docs/04 + docs/09 rules). A fake store stands in for
/// ALERTS/ALERT_RECIPIENTS/HARDWARE_COMMANDS, so dedup, thresholds, escalation, auto-close,
/// cooldown and the mode switch are proven here; the SQL side is covered by the integration tests.
/// </summary>
public class AlertServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private const int PatientId = 10;

    private static (AlertService service, FakeAlertStore store, MutableTime time) Build(
        AlertPolicyMode mode = AlertPolicyMode.AiPrimary, int devices = 1)
    {
        var store = new FakeAlertStore();
        store.RecipientMatrix[AlertSeverity.Warning] = new List<int> { 1, PatientId };
        store.RecipientMatrix[AlertSeverity.Critical] = new List<int> { 1, 2, PatientId };
        for (var i = 1; i <= devices; i++) store.Devices.Add(new Device { Id = i, SerialNumber = $"SIM-{i}" });

        var options = Options.Create(new AlertPolicyOptions
        {
            Mode = mode,
            ConsecutiveCriticalToOpen = 1,
            ConsecutiveWarningToOpen = 2,
            AutoCloseAfterNormalReadings = 5,
            CooldownMinutes = 5
        });
        var time = new MutableTime(Start);
        return (new AlertService(store, options, time, NullLogger<AlertService>.Instance), store, time);
    }

    private static RiskAssessment Ai(int id, RiskLevel level, DateTimeOffset at) => new()
    {
        Id = id, PatientId = PatientId, MeasurementId = id, Source = AssessmentSource.AiModel,
        ModelVersion = "stat-baseline", RiskLevel = level, FindingsJson = "[]",
        AssessedAt = at.UtcDateTime
    };

    private static RiskAssessment Rule(int id, string code, RiskLevel level, DateTimeOffset at) => new()
    {
        Id = id, PatientId = PatientId, MeasurementId = id, Source = AssessmentSource.RuleBased,
        ModelVersion = "rules-v1", RiskLevel = level,
        FindingsJson = $"[{{\"code\":\"{code}\",\"level\":\"{level}\"}}]",
        AssessedAt = at.UtcDateTime
    };

    [Fact]
    public async Task A_critical_ai_assessment_opens_one_alert_with_recipients_and_a_pending_command()
    {
        var (service, store, time) = Build();
        var assessment = Ai(1, RiskLevel.Critical, time.Now);
        store.Assessments.Add(assessment);

        await service.ProcessAssessmentAsync(assessment, default);

        var alert = Assert.Single(store.Alerts);
        Assert.Equal("AI_ANOMALY", alert.AlertType);
        Assert.Equal(AlertSeverity.Critical, alert.Severity);
        Assert.Equal(AlertStatus.Active, alert.Status);
        Assert.Equal(AlertTriggerKind.AiModel, alert.TriggerKind);
        Assert.Equal(3, store.RecipientsFor(alert).Count());
        var command = Assert.Single(store.Commands);
        Assert.Equal(HardwareCommandType.ActivateAlert, command.CommandType);
        Assert.Equal(HardwareCommandStatus.Pending, command.Status); // nothing publishes before the MQTT phase
        Assert.Contains("\"led\":true", command.CommandPayload);
    }

    [Fact]
    public async Task A_repeated_finding_updates_the_same_alert_instead_of_opening_a_second()
    {
        var (service, store, time) = Build();
        var first = Ai(1, RiskLevel.Critical, time.Now);
        store.Assessments.Add(first);
        await service.ProcessAssessmentAsync(first, default);

        time.Advance(TimeSpan.FromMinutes(1));
        var second = Ai(2, RiskLevel.Critical, time.Now);
        store.Assessments.Add(second);
        await service.ProcessAssessmentAsync(second, default);

        var alert = Assert.Single(store.Alerts);
        Assert.Equal(2, alert.OccurrenceCount);
        Assert.Equal(second.Id, alert.LastAssessmentId);
        Assert.Single(store.Commands); // no duplicate hardware command
    }

    [Fact]
    public async Task A_warning_needs_two_consecutive_readings_before_it_opens()
    {
        var (service, store, time) = Build();
        var first = Ai(1, RiskLevel.Warning, time.Now);
        store.Assessments.Add(first);
        await service.ProcessAssessmentAsync(first, default);
        Assert.Empty(store.Alerts);

        time.Advance(TimeSpan.FromMinutes(1));
        var second = Ai(2, RiskLevel.Warning, time.Now);
        store.Assessments.Add(second);
        await service.ProcessAssessmentAsync(second, default);

        var alert = Assert.Single(store.Alerts);
        Assert.Equal(AlertSeverity.Warning, alert.Severity);
        Assert.Empty(store.Commands); // Warning never drives hardware
        Assert.DoesNotContain(store.RecipientsFor(alert), u => u == 2); // other doctors are Critical-only
    }

    [Fact]
    public async Task Escalation_turns_a_warning_alert_critical_and_adds_the_missing_recipients()
    {
        var (service, store, time) = Build();
        foreach (var id in new[] { 1, 2 })
        {
            var a = Ai(id, RiskLevel.Warning, time.Now);
            store.Assessments.Add(a);
            await service.ProcessAssessmentAsync(a, default);
            time.Advance(TimeSpan.FromMinutes(1));
        }
        var alert = Assert.Single(store.Alerts);
        Assert.Equal(AlertSeverity.Warning, alert.Severity);

        var critical = Ai(3, RiskLevel.Critical, time.Now);
        store.Assessments.Add(critical);
        await service.ProcessAssessmentAsync(critical, default);

        Assert.Equal(AlertSeverity.Critical, alert.Severity);
        Assert.Contains(store.RecipientsFor(alert), u => u == 2); // escalation adds the extra doctor
        Assert.Single(store.Commands);                             // and the hardware command, once
    }

    [Fact]
    public async Task Reanalysis_and_quality_flagged_assessments_never_touch_alerts()
    {
        var (service, store, time) = Build();

        var reanalysis = Ai(1, RiskLevel.Critical, time.Now);
        reanalysis.IsReanalysis = true;
        store.Assessments.Add(reanalysis);
        await service.ProcessAssessmentAsync(reanalysis, default);

        var flagged = Ai(2, RiskLevel.Critical, time.Now);
        flagged.QualityFlag = true;
        store.Assessments.Add(flagged);
        await service.ProcessAssessmentAsync(flagged, default);

        Assert.Empty(store.Alerts);
        Assert.Empty(store.Commands);
    }

    [Fact]
    public async Task Five_normal_readings_auto_close_an_open_alert()
    {
        var (service, store, time) = Build();
        var critical = Ai(1, RiskLevel.Critical, time.Now);
        store.Assessments.Add(critical);
        await service.ProcessAssessmentAsync(critical, default);

        for (var i = 2; i <= 6; i++)
        {
            time.Advance(TimeSpan.FromMinutes(1));
            var normal = Ai(i, RiskLevel.Normal, time.Now);
            store.Assessments.Add(normal);
            await service.ProcessAssessmentAsync(normal, default);
        }

        var alert = Assert.Single(store.Alerts);
        Assert.Equal(AlertStatus.AutoClosed, alert.Status);
        Assert.NotNull(alert.ResolvedAt);
        Assert.Contains(store.Commands, c => c.CommandType == HardwareCommandType.CancelAlert);
    }

    [Fact]
    public async Task Cooldown_blocks_reopening_the_same_alert_type_right_after_resolving()
    {
        var (service, store, time) = Build();
        var first = Ai(1, RiskLevel.Critical, time.Now);
        store.Assessments.Add(first);
        await service.ProcessAssessmentAsync(first, default);

        var alert = Assert.Single(store.Alerts);
        alert.Status = AlertStatus.Resolved;
        alert.ResolvedAt = time.Now.UtcDateTime;
        alert.Severity = AlertSeverity.Critical;

        time.Advance(TimeSpan.FromMinutes(1));
        var again = Ai(2, RiskLevel.Critical, time.Now); // same severity, inside the cooldown
        store.Assessments.Add(again);
        await service.ProcessAssessmentAsync(again, default);

        Assert.Single(store.Alerts); // no new alert inside the cooldown window
    }

    [Fact]
    public async Task AiPrimary_ignores_rule_based_findings()
    {
        var (service, store, time) = Build(AlertPolicyMode.AiPrimary);
        var rule = Rule(1, "SPO2_LOW", RiskLevel.Critical, time.Now);
        store.Assessments.Add(rule);

        await service.ProcessAssessmentAsync(rule, default);

        Assert.Empty(store.Alerts); // stored informationally only (docs/09 owner decision)
    }

    [Fact]
    public async Task RulesPrimary_ignores_ai_findings_and_uses_the_rule_codes()
    {
        var (service, store, time) = Build(AlertPolicyMode.RulesPrimary);

        var ai = Ai(1, RiskLevel.Critical, time.Now);
        store.Assessments.Add(ai);
        await service.ProcessAssessmentAsync(ai, default);
        Assert.Empty(store.Alerts);

        var rule = Rule(2, "SPO2_LOW", RiskLevel.Critical, time.Now);
        store.Assessments.Add(rule);
        await service.ProcessAssessmentAsync(rule, default);

        var alert = Assert.Single(store.Alerts);
        Assert.Equal("SPO2_LOW", alert.AlertType);
        Assert.Equal(AlertTriggerKind.Rule, alert.TriggerKind);
    }

    [Fact]
    public async Task The_silence_fallback_can_force_a_rule_alert_marked_as_fallback()
    {
        var (service, store, time) = Build(AlertPolicyMode.AiPrimary);
        var rule = Rule(1, "SPO2_LOW", RiskLevel.Critical, time.Now);
        store.Assessments.Add(rule);

        await service.ProcessAssessmentAsync(rule, default, AlertTriggerKind.RuleFallback);

        var alert = Assert.Single(store.Alerts);
        Assert.Equal(AlertTriggerKind.RuleFallback, alert.TriggerKind);
        Assert.Equal("SPO2_LOW", alert.AlertType);
    }

    [Fact]
    public async Task Device_offline_opens_one_warning_alert_and_back_online_closes_it()
    {
        var (service, store, time) = Build();

        await service.ProcessDeviceOfflineAsync(PatientId, default);
        var alert = Assert.Single(store.Alerts);
        Assert.Equal("DEVICE_OFFLINE", alert.AlertType);
        Assert.Equal(AlertSeverity.Warning, alert.Severity);

        time.Advance(TimeSpan.FromMinutes(2));
        await service.ProcessDeviceOfflineAsync(PatientId, default);
        Assert.Single(store.Alerts);
        Assert.Equal(2, alert.OccurrenceCount);

        await service.ProcessDeviceBackOnlineAsync(PatientId, default);
        Assert.Equal(AlertStatus.AutoClosed, alert.Status);
    }

    // ------------------------------------------------------------------ fakes

    private sealed class MutableTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; private set; } = now;
        public void Advance(TimeSpan by) => Now = Now.Add(by);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeAlertStore : IAlertStore
    {
        public List<Alert> Alerts { get; } = new();
        public List<AlertRecipient> RecipientRows { get; } = new();
        public List<HardwareCommand> Commands { get; } = new();
        public List<RiskAssessment> Assessments { get; } = new();
        public List<Device> Devices { get; } = new();
        public Dictionary<AlertSeverity, List<int>> RecipientMatrix { get; } = new();

        public IEnumerable<int> RecipientsFor(Alert alert) =>
            RecipientRows.Where(r => r.AlertId == alert.AlertId).Select(r => r.UserId);

        public Task<Alert?> GetOpenAlertAsync(int patientId, string alertType, CancellationToken ct) =>
            Task.FromResult(Alerts.FirstOrDefault(a => a.PatientId == patientId && a.AlertType == alertType &&
                (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged)));

        public Task<Alert?> GetLastClosedAlertAsync(int patientId, string alertType, CancellationToken ct) =>
            Task.FromResult(Alerts.Where(a => a.PatientId == patientId && a.AlertType == alertType &&
                    a.Status is AlertStatus.Resolved or AlertStatus.AutoClosed or AlertStatus.Cancelled)
                .OrderByDescending(a => a.ResolvedAt).FirstOrDefault());

        public Task<List<RiskAssessment>> GetRecentAssessmentsAsync(int patientId, int count, AlertPolicyMode mode, CancellationToken ct)
        {
            var query = Assessments.Where(a => a.PatientId == patientId && !a.IsReanalysis && !a.QualityFlag);
            query = mode switch
            {
                AlertPolicyMode.AiPrimary => query.Where(a => a.Source == AssessmentSource.AiModel),
                AlertPolicyMode.RulesPrimary => query.Where(a => a.Source == AssessmentSource.RuleBased),
                _ => query
            };
            return Task.FromResult(query.OrderByDescending(a => a.AssessedAt).ThenByDescending(a => a.Id).Take(count).ToList());
        }

        public Task<List<Alert>> GetOpenAlertsAsync(int patientId, CancellationToken ct) =>
            Task.FromResult(Alerts.Where(a => a.PatientId == patientId &&
                (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged)).ToList());

        public Task<List<int>> ResolveRecipientUserIdsAsync(int patientId, AlertSeverity severity, CancellationToken ct) =>
            Task.FromResult(RecipientMatrix.TryGetValue(severity, out var ids) ? ids.ToList() : new List<int> { patientId });

        public Task<List<Device>> GetPatientDevicesAsync(int patientId, CancellationToken ct) =>
            Task.FromResult(Devices.ToList());

        public Task<bool> HasLiveCommandAsync(Guid alertId, int deviceId, HardwareCommandType type, CancellationToken ct) =>
            Task.FromResult(Commands.Any(c => c.AlertId == alertId && c.DeviceId == deviceId && c.CommandType == type &&
                c.Status is HardwareCommandStatus.Pending or HardwareCommandStatus.Published or HardwareCommandStatus.DeviceReceived));

        public void AddAlert(Alert alert) => Alerts.Add(alert);

        public void AddRecipient(AlertRecipient recipient) => RecipientRows.Add(recipient);

        public void AddHardwareCommand(HardwareCommand command) => Commands.Add(command);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
