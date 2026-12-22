using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

public class Device
{
    public int Id { get; set; }
    public string SerialNumber { get; set; } = ""; // unique; used in MQTT topics later
    public DeviceType DeviceType { get; set; }
    public string? Model { get; set; }
    public int? PatientId { get; set; } // NULL = registered but not linked to a patient yet
    public ConnectionStatus ConnectionStatus { get; set; } = ConnectionStatus.Unknown;
    public DateTime? LastSeenAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public PatientProfile? Patient { get; set; }
    public ICollection<Measurement> Measurements { get; set; } = new List<Measurement>();
}
