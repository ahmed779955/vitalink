using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Alerts;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>EF Core implementation of the alert engine's data needs.</summary>
public class AlertStore : IAlertStore
{
    private readonly VitalinkDbContext _db;

    public AlertStore(VitalinkDbContext db) => _db = db;

    public Task<Alert?> GetOpenAlertAsync(int patientId, string alertType, CancellationToken ct) =>
        _db.Alerts.Include(a => a.Recipients).FirstOrDefaultAsync(a =>
            a.PatientId == patientId && a.AlertType == alertType &&
            (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged), ct);

    public Task<Alert?> GetLastClosedAlertAsync(int patientId, string alertType, CancellationToken ct) =>
        _db.Alerts.Where(a => a.PatientId == patientId && a.AlertType == alertType &&
                (a.Status == AlertStatus.Resolved || a.Status == AlertStatus.AutoClosed || a.Status == AlertStatus.Cancelled))
            .OrderByDescending(a => a.ResolvedAt).FirstOrDefaultAsync(ct);

    public Task<List<RiskAssessment>> GetRecentAssessmentsAsync(int patientId, int count, AlertPolicyMode mode, CancellationToken ct)
    {
        var query = _db.RiskAssessments.Where(r => r.PatientId == patientId && !r.IsReanalysis && !r.QualityFlag);
        query = mode switch
        {
            AlertPolicyMode.AiPrimary => query.Where(r => r.Source == AssessmentSource.AiModel),
            AlertPolicyMode.RulesPrimary => query.Where(r => r.Source == AssessmentSource.RuleBased),
            _ => query
        };
        return query.OrderByDescending(r => r.AssessedAt).Take(count).ToListAsync(ct);
    }

    public Task<List<Alert>> GetOpenAlertsAsync(int patientId, CancellationToken ct) =>
        _db.Alerts.Include(a => a.Recipients).Where(a =>
            a.PatientId == patientId && (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged))
            .ToListAsync(ct);

    /// <summary>docs/04 recipient matrix: responsible doctors (fallback: all active), patient; caregivers only for Critical with consent + flag.</summary>
    public async Task<List<int>> ResolveRecipientUserIdsAsync(int patientId, AlertSeverity severity, CancellationToken ct)
    {
        var responsible = await _db.DoctorPatientAssignments
            .Where(a => a.PatientId == patientId && a.EndedAt == null && a.IsResponsible)
            .Select(a => a.DoctorId).ToListAsync(ct);

        var doctors = responsible;
        if (severity == AlertSeverity.Critical && responsible.Count == 0)
            doctors = await _db.DoctorPatientAssignments
                .Where(a => a.PatientId == patientId && a.EndedAt == null)
                .Select(a => a.DoctorId).ToListAsync(ct);

        var recipients = new HashSet<int>(doctors) { patientId };

        if (severity == AlertSeverity.Critical)
        {
            var caregivers = await _db.CaregiverPatientAssignments
                .Where(a => a.PatientId == patientId && a.EndedAt == null && a.ConsentAt != null && a.CanReceiveCriticalAlerts)
                .Select(a => a.CaregiverId).ToListAsync(ct);
            foreach (var c in caregivers) recipients.Add(c);
        }
        return recipients.ToList();
    }

    public Task<List<Device>> GetPatientDevicesAsync(int patientId, CancellationToken ct) =>
        _db.Devices.Where(d => d.PatientId == patientId).ToListAsync(ct);

    public Task<bool> HasLiveCommandAsync(Guid alertId, int deviceId, HardwareCommandType type, CancellationToken ct) =>
        _db.HardwareCommands.AnyAsync(c => c.AlertId == alertId && c.DeviceId == deviceId && c.CommandType == type &&
            (c.Status == HardwareCommandStatus.Pending || c.Status == HardwareCommandStatus.Published || c.Status == HardwareCommandStatus.DeviceReceived), ct);

    public void AddAlert(Alert alert) => _db.Alerts.Add(alert);
    public void AddRecipient(AlertRecipient recipient) => _db.AlertRecipients.Add(recipient);
    public void AddHardwareCommand(HardwareCommand command) => _db.HardwareCommands.Add(command);
    public Task SaveChangesAsync(CancellationToken ct) => _db.SaveChangesAsync(ct);
}
