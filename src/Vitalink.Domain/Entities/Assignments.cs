namespace Vitalink.Domain.Entities;

// Assignment history is kept forever (EndedAt, never deleted). The filtered unique index
// (WHERE EndedAt IS NULL) is what allows re-assigning after an old assignment ended.

public class DoctorPatientAssignment
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public int PatientId { get; set; }
    public bool IsResponsible { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public DoctorProfile Doctor { get; set; } = null!;
    public PatientProfile Patient { get; set; } = null!;
}

public class CaregiverPatientAssignment
{
    public int Id { get; set; }
    public int CaregiverId { get; set; }
    public int PatientId { get; set; }
    public string Relationship { get; set; } = "";
    public bool CanReceiveCriticalAlerts { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? ConsentAt { get; set; } // NULL = pending: caregiver has NO access yet
    public DateTime? EndedAt { get; set; }

    public CaregiverProfile Caregiver { get; set; } = null!;
    public PatientProfile Patient { get; set; } = null!;
}
