using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Vitalink.Application.Alerts;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Application.Interfaces;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// Alert reads and the recipient-side lifecycle (read / acknowledge / resolve).
/// Visibility follows the docs/05 matrix: doctors see their assigned patients' alerts,
/// patients their own, caregivers only alerts where they are a recipient. Anything else is 404.
/// </summary>
public class AlertQueryService
{
    private readonly VitalinkDbContext _db;
    private readonly IPatientAccessService _access;
    private readonly AlertService _alerts;
    private readonly TimeProvider _time;
    private readonly ILogger<AlertQueryService> _logger;

    public AlertQueryService(VitalinkDbContext db, IPatientAccessService access, AlertService alerts,
        TimeProvider time, ILogger<AlertQueryService> logger)
    {
        _db = db; _access = access; _alerts = alerts; _time = time; _logger = logger;
    }

    public async Task<PagedResult<AlertListItemDto>> ListAsync(int userId, string role, AlertListFilter filter, CancellationToken ct)
    {
        var page = Paging.ClampPage(filter.Page);
        var pageSize = Paging.ClampPageSize(filter.PageSize);

        var accessible = await _access.GetAccessiblePatientIdsAsync(userId, role, ct);
        var query = _db.Alerts.AsNoTracking().Where(a => accessible.Contains(a.PatientId));

        if (role == nameof(Role.Caregiver))
            query = query.Where(a => a.Recipients.Any(r => r.UserId == userId)); // only where they were notified

        if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            if (!Enum.TryParse<AlertStatus>(filter.Status, ignoreCase: true, out var status))
                throw new ServiceException(400, "INVALID_FILTER", "status must be Active, Acknowledged, Resolved, Cancelled or AutoClosed");
            query = query.Where(a => a.Status == status);
        }
        if (!string.IsNullOrWhiteSpace(filter.Severity))
        {
            if (!Enum.TryParse<AlertSeverity>(filter.Severity, ignoreCase: true, out var severity))
                throw new ServiceException(400, "INVALID_FILTER", "severity must be Warning or Critical");
            query = query.Where(a => a.Severity == severity);
        }
        if (filter.PatientId.HasValue)
        {
            await _access.RequireAsync(userId, role, filter.PatientId.Value, PatientAccessLevel.CaregiverRead, ct);
            query = query.Where(a => a.PatientId == filter.PatientId.Value);
        }
        if (filter.From.HasValue) query = query.Where(a => a.OpenedAt >= filter.From.Value);
        if (filter.To.HasValue) query = query.Where(a => a.OpenedAt <= filter.To.Value);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(a => a.OpenedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new
            {
                a.AlertId, a.PatientId, PatientName = a.Patient.User.FullName,
                a.AlertType, a.Severity, a.Status, a.Message, a.OccurrenceCount, a.OpenedAt, a.LastSeenAt,
                AcknowledgedByMe = a.Recipients.Any(r => r.UserId == userId && r.AcknowledgedAt != null),
                IsRead = a.Recipients.Any(r => r.UserId == userId && r.ReadAt != null)
            })
            .ToListAsync(ct);

        var items = rows.Select(r => new AlertListItemDto(
            r.AlertId, r.PatientId, r.PatientName, r.AlertType, r.Severity.ToString(), r.Status.ToString(),
            r.Message, r.OccurrenceCount, r.OpenedAt, r.LastSeenAt, r.AcknowledgedByMe, r.IsRead)).ToList();

        return new PagedResult<AlertListItemDto>(items, page, pageSize, total);
    }

    public async Task<UnreadCountDto> UnreadCountAsync(int userId, string role, CancellationToken ct)
    {
        var accessible = await _access.GetAccessiblePatientIdsAsync(userId, role, ct);
        var query = _db.Alerts.AsNoTracking().Where(a => accessible.Contains(a.PatientId));
        if (role == nameof(Role.Caregiver))
            query = query.Where(a => a.Recipients.Any(r => r.UserId == userId));

        var unread = await query.CountAsync(a =>
            (a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged)
            && a.Recipients.Any(r => r.UserId == userId && r.ReadAt == null), ct);
        var open = await query.CountAsync(a => a.Status == AlertStatus.Active || a.Status == AlertStatus.Acknowledged, ct);
        return new UnreadCountDto(unread, open);
    }

    public async Task<AlertDetailDto> DetailAsync(Guid alertId, int userId, string role, CancellationToken ct)
    {
        var alert = await _db.Alerts.AsNoTracking()
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Include(a => a.Recipients).ThenInclude(r => r.User)
            .Include(a => a.HardwareCommands)
            .Include(a => a.TriggerAssessment)
            .Include(a => a.LastAssessment)
            .FirstOrDefaultAsync(a => a.AlertId == alertId, ct)
            ?? throw new ServiceException(404, "ALERT_NOT_FOUND", "Alert not found");

        await _access.RequireAsync(userId, role, alert.PatientId, PatientAccessLevel.CaregiverRead, ct);
        if (role == nameof(Role.Caregiver) && alert.Recipients.All(r => r.UserId != userId))
            throw new ServiceException(404, "ALERT_NOT_FOUND", "Alert not found");

        var mine = alert.Recipients.FirstOrDefault(r => r.UserId == userId);
        return new AlertDetailDto(
            alert.AlertId, alert.PatientId, alert.Patient.User.FullName, alert.AlertType,
            alert.Severity.ToString(), alert.Status.ToString(), alert.Message, alert.TriggerKind.ToString(),
            alert.OccurrenceCount, alert.OpenedAt, alert.LastSeenAt, alert.ResolvedAt, alert.ResolvedByUserId,
            ToDto(alert.TriggerAssessment), ToDto(alert.LastAssessment),
            alert.Recipients.OrderBy(r => r.NotifiedAt)
                .Select(r => new AlertRecipientDto(r.UserId, r.User.FullName, r.User.Role.ToString(),
                    r.NotifiedAt, r.ReadAt, r.AcknowledgedAt)).ToList(),
            alert.HardwareCommands.OrderByDescending(c => c.CreatedAt)
                .Select(c => new AlertCommandDto(c.CommandId, c.DeviceId, c.CommandType.ToString(), c.Status.ToString(),
                    c.CreatedAt, c.ExpiresAt, c.CompletedAt, c.StatusDetail)).ToList(),
            mine?.AcknowledgedAt != null, mine?.ReadAt != null);
    }

    /// <summary>Marks the caller's recipient row as read. Idempotent.</summary>
    public async Task ReadAsync(Guid alertId, int userId, string role, CancellationToken ct)
    {
        var alert = await LoadForMemberAsync(alertId, userId, role, ct);
        var mine = alert.Recipients.FirstOrDefault(r => r.UserId == userId)
            ?? throw ServiceException.AccessDenied();
        if (mine.ReadAt == null)
        {
            mine.ReadAt = _time.GetUtcNow().UtcDateTime;
            await _db.SaveChangesAsync(ct);
        }
    }

    /// <summary>A recipient (or the assigned doctor) acknowledges: Active -> Acknowledged.</summary>
    public async Task AcknowledgeAsync(Guid alertId, int userId, string role, CancellationToken ct)
    {
        var alert = await LoadForMemberAsync(alertId, userId, role, ct);
        var mine = alert.Recipients.FirstOrDefault(r => r.UserId == userId);

        var isAssignedDoctor = role == nameof(Role.Doctor) &&
            await _db.DoctorPatientAssignments.AnyAsync(a =>
                a.DoctorId == userId && a.PatientId == alert.PatientId && a.EndedAt == null, ct);

        if (mine == null && !isAssignedDoctor)
            throw ServiceException.AccessDenied();

        var now = _time.GetUtcNow().UtcDateTime;
        if (mine != null)
        {
            mine.AcknowledgedAt ??= now;
            mine.ReadAt ??= now;
        }
        if (alert.Status == AlertStatus.Active)
            alert.Status = AlertStatus.Acknowledged;
        else if (alert.Status is AlertStatus.Resolved or AlertStatus.Cancelled or AlertStatus.AutoClosed)
        {
            throw new ServiceException(409, "ALERT_NOT_OPEN", "This alert is already closed");
        }
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Assigned doctor resolves: Resolved + queues a CancelAlert command for live device commands.</summary>
    public async Task ResolveAsync(Guid alertId, int userId, string role, CancellationToken ct)
    {
        await _access.RequireAsync(userId, role, await PatientIdOfAsync(alertId, ct), PatientAccessLevel.DoctorWrite, ct);

        var alert = await _db.Alerts.Include(a => a.Recipients)
            .FirstOrDefaultAsync(a => a.AlertId == alertId, ct)
            ?? throw new ServiceException(404, "ALERT_NOT_FOUND", "Alert not found");

        if (alert.Status is AlertStatus.Resolved or AlertStatus.AutoClosed or AlertStatus.Cancelled)
            throw new ServiceException(409, "ALREADY_RESOLVED", "This alert is already closed");

        var now = _time.GetUtcNow().UtcDateTime;
        alert.Status = AlertStatus.Resolved;
        alert.ResolvedAt = now;
        alert.ResolvedByUserId = userId;
        await _alerts.QueueCancelCommandsAsync(alert, ct);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Alert {AlertId} resolved by user {UserId}", alertId, userId);
    }

    private async Task<int> PatientIdOfAsync(Guid alertId, CancellationToken ct) =>
        await _db.Alerts.AsNoTracking().Where(a => a.AlertId == alertId)
            .Select(a => (int?)a.PatientId).FirstOrDefaultAsync(ct)
        ?? throw new ServiceException(404, "ALERT_NOT_FOUND", "Alert not found");

    private async Task<Alert> LoadForMemberAsync(Guid alertId, int userId, string role, CancellationToken ct)
    {
        var alert = await _db.Alerts.Include(a => a.Recipients)
            .FirstOrDefaultAsync(a => a.AlertId == alertId, ct)
            ?? throw new ServiceException(404, "ALERT_NOT_FOUND", "Alert not found");
        await _access.RequireAsync(userId, role, alert.PatientId, PatientAccessLevel.CaregiverRead, ct);
        return alert;
    }

    private static AlertAssessmentDto? ToDto(RiskAssessment? a) => a == null
        ? null
        : new AlertAssessmentDto(a.Id, a.Source.ToString(), a.ModelVersion, a.RiskLevel.ToString(),
            a.RiskScore, a.ConfidenceScore, a.Explanation, a.QualityFlag, a.IsReanalysis, a.AssessedAt);
}
