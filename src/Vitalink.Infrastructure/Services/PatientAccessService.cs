using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Application.Interfaces;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

/// <summary>
/// The docs/05 access matrix as ONE query set. Doctor: active assignment. Patient: self.
/// Caregiver: active link AND patient consent (ConsentAt not null).
/// </summary>
public class PatientAccessService : IPatientAccessService
{
    private readonly VitalinkDbContext _db;

    public PatientAccessService(VitalinkDbContext db) => _db = db;

    public async Task<PatientAccessLevel> GetAccessLevelAsync(int userId, string role, int patientId, CancellationToken ct)
    {
        switch (role)
        {
            case nameof(Role.Doctor):
                var assigned = await _db.DoctorPatientAssignments
                    .AnyAsync(a => a.DoctorId == userId && a.PatientId == patientId && a.EndedAt == null, ct);
                return assigned ? PatientAccessLevel.DoctorWrite : PatientAccessLevel.None;

            case nameof(Role.Patient):
                return userId == patientId ? PatientAccessLevel.SelfRead : PatientAccessLevel.None;

            case nameof(Role.Caregiver):
                var linked = await _db.CaregiverPatientAssignments
                    .AnyAsync(a => a.CaregiverId == userId && a.PatientId == patientId
                        && a.EndedAt == null && a.ConsentAt != null, ct);
                return linked ? PatientAccessLevel.CaregiverRead : PatientAccessLevel.None;

            default:
                return PatientAccessLevel.None;
        }
    }

    public async Task<PatientAccessLevel> RequireAsync(int userId, string role, int patientId, PatientAccessLevel minimum, CancellationToken ct)
    {
        var level = await GetAccessLevelAsync(userId, role, patientId, ct);
        // 404 (not 403) so an outsider cannot tell whether the patient exists.
        if (level == PatientAccessLevel.None || level < minimum)
            throw ServiceException.NotFound("Patient");
        return level;
    }

    public async Task<IReadOnlyList<int>> GetAccessiblePatientIdsAsync(int userId, string role, CancellationToken ct)
    {
        return role switch
        {
            nameof(Role.Doctor) => await _db.DoctorPatientAssignments
                .Where(a => a.DoctorId == userId && a.EndedAt == null)
                .Select(a => a.PatientId).ToListAsync(ct),
            nameof(Role.Patient) => new List<int> { userId },
            nameof(Role.Caregiver) => await _db.CaregiverPatientAssignments
                .Where(a => a.CaregiverId == userId && a.EndedAt == null && a.ConsentAt != null)
                .Select(a => a.PatientId).ToListAsync(ct),
            _ => new List<int>()
        };
    }
}
