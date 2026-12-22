using System.ComponentModel.DataAnnotations;

namespace Vitalink.Application.DTOs;

public record PatientListItem(
    int Id, string FullName, int Age, string Gender,
    string? LatestRiskLevel, int OpenAlertsCount, string? DeviceStatus, DateTime? LastMeasurementAt);

public record PatientDetailDto(
    int Id, string FullName, string Email, string? PhoneNumber, int Age, string Gender, DateOnly DateOfBirth,
    string? MedicalHistory, string? BaselineConditions, bool IsActive, DateTime CreatedAt,
    IReadOnlyList<DeviceDto> Devices, IReadOnlyList<CareTeamMemberDto> CareTeam,
    IReadOnlyList<EmergencyContactDto> EmergencyContacts);

public record CreatePatientRequest(
    [property: Required, MaxLength(200)] string FullName,
    [property: Required, EmailAddress, MaxLength(256)] string Email,
    [property: MaxLength(50)] string? PhoneNumber,
    [property: Required] DateOnly DateOfBirth,
    [property: Required, RegularExpression("Male|Female")] string Gender,
    string? MedicalHistory,
    string? BaselineConditions);

// temporaryPassword is shown ONCE to the creating doctor (prototype simplification, documented).
public record CreatePatientResponse(int Id, string FullName, string Email, string TemporaryPassword);

public record UpdatePatientRequest(
    [property: Required, MaxLength(200)] string FullName,
    [property: MaxLength(50)] string? PhoneNumber,
    [property: Required] DateOnly DateOfBirth,
    [property: Required, RegularExpression("Male|Female")] string Gender,
    string? MedicalHistory,
    string? BaselineConditions);

public record SetPatientStatusRequest(bool IsActive);

public record EmergencyContactDto(int Id, string FullName, string Relationship, string PhoneNumber);

public record UpsertEmergencyContactRequest(
    [property: Required, MaxLength(200)] string FullName,
    [property: Required, MaxLength(80)] string Relationship,
    [property: Required, MaxLength(50), Phone] string PhoneNumber);
