using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Alerts;
using Vitalink.Application.Dashboard;
using Vitalink.Application.Interfaces;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// Doctor dashboard summary (docs/05): counts, risk distribution and the five most recent alerts,
/// computed only over the doctor's assigned patients. Refreshed every 5-10 s by the frontend,
/// so every query here is bounded (no full-table scans of assessments).
/// </summary>
public class DashboardService
{
    private readonly VitalinkDbContext _db;
    private readonly IPatientAccessService _access;
    private readonly AlertQueryService _alerts;

    public DashboardService(VitalinkDbContext db, IPatientAccessService access, AlertQueryService alerts)
    {
        _db = db; _access = access; _alerts = alerts;
    }

    public async Task<DashboardSummaryDto> SummaryAsync(int userId, string role, CancellationToken ct)
    {
        var patientIds = (await _access.GetAccessiblePatientIdsAsync(userId, role, ct)).ToList();

        var activeCritical = await _db.Alerts.CountAsync(a => patientIds.Contains(a.PatientId) &&
            (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged) &&
            a.Severity == AlertSeverity.Critical, ct);
        var activeWarning = await _db.Alerts.CountAsync(a => patientIds.Contains(a.PatientId) &&
            (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged) &&
            a.Severity == AlertSeverity.Warning, ct);

        var devices = await _db.Devices.AsNoTracking()
            .Where(d => d.PatientId != null && patientIds.Contains(d.PatientId.Value))
            .Select(d => d.ConnectionStatus).ToListAsync(ct);
        var online = devices.Count(s => s == ConnectionStatus.Online);
        var offline = devices.Count(s => s == ConnectionStatus.Offline);

        var risk = await RiskDistributionAsync(patientIds, ct);
        var recent = await _alerts.ListAsync(userId, role, new AlertListFilter(PageSize: 5), ct);

        var lastMeasurementAt = await _db.Measurements.AsNoTracking()
            .Where(m => patientIds.Contains(m.PatientId))
            .MaxAsync(m => (DateTime?)m.MeasuredAt, ct);

        return new DashboardSummaryDto(
            patientIds.Count,
            new DashboardCountsDto(activeCritical, activeWarning),
            new DashboardDevicesDto(online, offline, devices.Count),
            risk,
            recent.Items,
            lastMeasurementAt);
    }

    /// <summary>Each patient's newest risk level (AI verdict preferred on a tie), or Unknown when never assessed.</summary>
    private async Task<DashboardRiskDto> RiskDistributionAsync(List<int> patientIds, CancellationToken ct)
    {
        var newest = await _db.RiskAssessments.AsNoTracking()
            .Where(r => patientIds.Contains(r.PatientId))
            .GroupBy(r => r.PatientId)
            .Select(g => new { PatientId = g.Key, AssessedAt = g.Max(x => x.AssessedAt) })
            .ToListAsync(ct);

        var normal = 0; var warning = 0; var critical = 0;
        if (newest.Count > 0)
        {
            var times = newest.Select(n => n.AssessedAt).Distinct().ToList();
            var rows = await _db.RiskAssessments.AsNoTracking()
                .Where(r => patientIds.Contains(r.PatientId) && times.Contains(r.AssessedAt))
                .Select(r => new { r.PatientId, r.AssessedAt, r.RiskLevel, r.Source })
                .ToListAsync(ct);

            foreach (var n in newest)
            {
                var hit = rows.Where(r => r.PatientId == n.PatientId && r.AssessedAt == n.AssessedAt)
                    .OrderBy(r => r.Source) // AiModel before RuleBased
                    .FirstOrDefault();
                switch (hit?.RiskLevel)
                {
                    case RiskLevel.Normal: normal++; break;
                    case RiskLevel.Warning: warning++; break;
                    case RiskLevel.Critical: critical++; break;
                }
            }
        }

        return new DashboardRiskDto(normal, warning, critical, patientIds.Count - normal - warning - critical);
    }
}
