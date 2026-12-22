namespace Vitalink.Application.Interfaces;

public enum PatientAccessLevel { None, CaregiverRead, SelfRead, DoctorWrite }

/// <summary>
/// THE central access decision for every patient-scoped endpoint (docs/05 matrix).
/// Callers get a level; services decide what to show (e.g. caregiver never sees MedicalHistory).
/// Inaccessible patient => the endpoint returns 404, never 403, so existence is not leaked.
/// </summary>
public interface IPatientAccessService
{
    Task<PatientAccessLevel> GetAccessLevelAsync(int userId, string role, int patientId, CancellationToken ct);

    /// <summary>Throws 404 when the level is below <paramref name="minimum"/>.</summary>
    Task<PatientAccessLevel> RequireAsync(int userId, string role, int patientId, PatientAccessLevel minimum, CancellationToken ct);

    /// <summary>Ids of patients the caller may list (Doctor: active assignments; Caregiver: active link + consent).</summary>
    Task<IReadOnlyList<int>> GetAccessiblePatientIdsAsync(int userId, string role, CancellationToken ct);
}
