using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

/// <summary>
/// Record of an intent to make a patient's device act (LED + vibration). Before the MQTT
/// phase nothing publishes these, so they stay Pending until the expiry service marks them
/// Expired. DeviceExecuted is set ONLY from a device ack - delivery never proves execution.
/// </summary>
public class HardwareCommand
{
    public Guid CommandId { get; set; } // generated in code; device dedups on it
    public Guid? AlertId { get; set; }
    public int PatientId { get; set; }
    public int DeviceId { get; set; }
    public HardwareCommandType CommandType { get; set; }
    public HardwareCommandStatus Status { get; set; } = HardwareCommandStatus.Pending;
    public string CommandPayload { get; set; } = "{}"; // CHECK ISJSON - see docs/04 for the schema
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int AttemptCount { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? StatusDetail { get; set; }

    public Alert? Alert { get; set; }
    public Device Device { get; set; } = null!;
    public PatientProfile Patient { get; set; } = null!;
}
