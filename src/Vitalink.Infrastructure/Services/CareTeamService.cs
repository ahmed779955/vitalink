using Microsoft.EntityFrameworkCore;
using Vitalink.Application.Common;
using Vitalink.Domain.Entities;
using Vitalink.Domain.Enums;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Infrastructure.Services;

public class CareTeamService
{
    private readonly VitalinkDbContext _db;
    private readonly TimeProvider _time;

    public CareTeamService(VitalinkDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task<int> AddDoctorAsync(int patientId, int doctorId, bool isResponsible, CancellationToken ct)
    {
        _ = await _db.DoctorProfiles.AnyAsync(d => d.Id == doctorId, ct)
            ? 0 : throw ServiceException.NotFound("Doctor");
        var duplicate = await _db.DoctorPatientAssignments
            .AnyAsync(a => a.PatientId == patientId && a.DoctorId == doctorId && a.EndedAt == null, ct);
        if (duplicate)
            throw new ServiceException(409, "DUPLICATE_ASSIGNMENT", "This doctor is already assigned to the patient");
        var now = _time.GetUtcNow().UtcDateTime;
        var entity = _db.DoctorPatientAssignments.Add(new DoctorPatientAssignment
        { DoctorId = doctorId, PatientId = patientId, IsResponsible = isResponsible, AssignedAt = now });
        await _db.SaveChangesAsync(ct);
        return entity.Entity.Id;
    }

    public async Task EndDoctorAssignmentAsync(int patientId, int assignmentId, CancellationToken ct)
    {
        var a = await _db.DoctorPatientAssignments
            .FirstOrDefaultAsync(x => x.Id == assignmentId && x.PatientId == patientId && x.EndedAt == null, ct)
            ?? throw ServiceException.NotFound("Assignment");
        a.EndedAt = _time.GetUtcNow().UtcDateTime; // history kept, never deleted
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>Links a caregiver. ConsentAt stays NULL: the caregiver has NO access until the patient consents.</summary>
    public async Task<int> LinkCaregiverAsync(int patientId, string caregiverEmail, string relationship, bool canReceiveCritical, CancellationToken ct)
    {
        var caregiver = await _db.Users.FirstOrDefaultAsync(u => u.Email == caregiverEmail.Trim() && u.Role == Role.Caregiver, ct)
            ?? throw new ServiceException(404, "NOT_FOUND", "No caregiver account with this email");
        var duplicate = await _db.CaregiverPatientAssignments
            .AnyAsync(a => a.PatientId == patientId && a.CaregiverId == caregiver.Id && a.EndedAt == null, ct);
        if (duplicate)
            throw new ServiceException(409, "DUPLICATE_ASSIGNMENT", "This caregiver is already linked to the patient");
        var entity = _db.CaregiverPatientAssignments.Add(new CaregiverPatientAssignment
        {
            CaregiverId = caregiver.Id, PatientId = patientId, Relationship = relationship,
            CanReceiveCriticalAlerts = canReceiveCritical, AssignedAt = _time.GetUtcNow().UtcDateTime, ConsentAt = null
        });
        await _db.SaveChangesAsync(ct);
        return entity.Entity.Id;
    }

    /// <summary>Consent is given by the PATIENT, never by the caregiver (ERD v2 section 2).</summary>
    public async Task GrantConsentAsync(int assignmentId, int actingPatientId, CancellationToken ct)
    {
        var a = await _db.CaregiverPatientAssignments
            .FirstOrDefaultAsync(x => x.Id == assignmentId && x.EndedAt == null, ct)
            ?? throw ServiceException.NotFound("Caregiver link");
        if (a.PatientId != actingPatientId)
            throw ServiceException.AccessDenied(); // only the linked patient can consent
        a.ConsentAt ??= _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
    }

    public async Task RevokeCaregiverAsync(int assignmentId, CancellationToken ct)
    {
        var a = await _db.CaregiverPatientAssignments
            .FirstOrDefaultAsync(x => x.Id == assignmentId && x.EndedAt == null, ct)
            ?? throw ServiceException.NotFound("Caregiver link");
        a.EndedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
    }
}
