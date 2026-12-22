using System.ComponentModel.DataAnnotations;

namespace Vitalink.Application.DTOs;

public record DeviceDto(
    int Id, string SerialNumber, string DeviceType, string? Model,
    int? PatientId, string ConnectionStatus, DateTime? LastSeenAt);

public record CreateDeviceRequest(
    [property: Required, MaxLength(64)] string SerialNumber,
    [property: Required, RegularExpression("Wearable|BloodPressureMonitor|GlucoseMeter|Simulator")] string DeviceType,
    [property: MaxLength(120)] string? Model,
    int? PatientId);

public record UpdateDeviceRequest(
    [property: MaxLength(120)] string? Model,
    int? PatientId); // null = keep current; explicit Unassign flag below

public record AssignDeviceRequest(int? PatientId); // null = unassign
