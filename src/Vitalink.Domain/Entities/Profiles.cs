using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

// Profile tables share their PK with Users.Id and repeat the Role column with a CHECK.
// The composite FK (Id, Role) -> Users(Id, Role) makes it impossible for a Doctor user
// to hold a PatientProfile (ERD v2 section 1).

public class DoctorProfile
{
    public int Id { get; set; } // = Users.Id
    public Role Role { get; set; } = Role.Doctor; // CHECK Role = 'Doctor'
    public string? Specialty { get; set; }
    public DateTime CreatedAt { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public ICollection<DoctorPatientAssignment> Assignments { get; set; } = new List<DoctorPatientAssignment>();
}

public class PatientProfile
{
    public int Id { get; set; } // = Users.Id
    public Role Role { get; set; } = Role.Patient;
    public DateOnly DateOfBirth { get; set; }
    public Gender Gender { get; set; }
    public string? MedicalHistory { get; set; }      // Doctor/Patient only, never Caregiver
    public string? BaselineConditions { get; set; }  // Doctor/Patient only
    public DateTime CreatedAt { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public ICollection<EmergencyContact> EmergencyContacts { get; set; } = new List<EmergencyContact>();
    public ICollection<DoctorPatientAssignment> DoctorAssignments { get; set; } = new List<DoctorPatientAssignment>();
    public ICollection<CaregiverPatientAssignment> CaregiverAssignments { get; set; } = new List<CaregiverPatientAssignment>();
    public ICollection<Device> Devices { get; set; } = new List<Device>();
    public ICollection<Measurement> Measurements { get; set; } = new List<Measurement>();
    public ICollection<Alert> Alerts { get; set; } = new List<Alert>();
}

public class CaregiverProfile
{
    public int Id { get; set; } // = Users.Id
    public Role Role { get; set; } = Role.Caregiver;
    public DateTime CreatedAt { get; set; }

    public ApplicationUser User { get; set; } = null!;
    public ICollection<CaregiverPatientAssignment> Assignments { get; set; } = new List<CaregiverPatientAssignment>();
}

public class EmergencyContact
{
    public int Id { get; set; }
    public int PatientId { get; set; }
    public string FullName { get; set; } = "";
    public string Relationship { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public DateTime CreatedAt { get; set; }

    public PatientProfile Patient { get; set; } = null!;
}
