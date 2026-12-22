using Microsoft.AspNetCore.Identity;
using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

/// <summary>
/// The single user account for every role. Role is ONE column (no Identity role tables,
/// owner decision in AGENTS.md). The (Id, Role) alternate key lets profile tables prove
/// through a composite FK that a profile can only match its user's role.
/// </summary>
public class ApplicationUser : IdentityUser<int>
{
    public string FullName { get; set; } = "";
    public Role Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }

    public DoctorProfile? DoctorProfile { get; set; }
    public PatientProfile? PatientProfile { get; set; }
    public CaregiverProfile? CaregiverProfile { get; set; }
}
