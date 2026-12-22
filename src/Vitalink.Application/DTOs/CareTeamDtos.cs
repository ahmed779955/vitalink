using System.ComponentModel.DataAnnotations;

namespace Vitalink.Application.DTOs;

public record CareTeamMemberDto(
    int AssignmentId, int UserId, string FullName, string Kind, // "Doctor" | "Caregiver"
    bool IsResponsible, string LinkStatus, // "active" | "pendingConsent" | "ended"
    bool CanReceiveCriticalAlerts, string? Relationship);

public record DoctorListItem(int Id, string FullName, string Email, string? Specialty);

public record AddDoctorRequest([property: Required] int DoctorId, bool IsResponsible);

public record LinkCaregiverRequest(
    [property: Required, EmailAddress] string CaregiverEmail,
    [property: Required, MaxLength(80)] string Relationship,
    bool CanReceiveCriticalAlerts);
