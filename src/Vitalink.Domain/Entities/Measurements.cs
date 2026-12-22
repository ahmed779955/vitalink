using Vitalink.Domain.Enums;

namespace Vitalink.Domain.Entities;

public class MeasurementType
{
    public int Id { get; set; }
    public string Code { get; set; } = "";       // e.g. HeartRate (unique, stable - UI translates by Code)
    public string DisplayName { get; set; } = ""; // English reference name
    public string Unit { get; set; } = "";        // canonical unit, e.g. bpm
    // Sensor-sanity limits only: they reject impossible readings (broken sensor), NOT medical thresholds.
    public decimal? MinPlausibleValue { get; set; }
    public decimal? MaxPlausibleValue { get; set; }
}

public class Measurement
{
    public long Id { get; set; }
    public Guid EventId { get; set; }            // unique: idempotent ingestion key
    public int? DeviceId { get; set; }           // NULL allowed (manual entry)
    public int PatientId { get; set; }           // ALWAYS derived from the device, never trusted from the request body
    public MeasurementSource Source { get; set; }
    public int? Sequence { get; set; }           // device counter; resets on reboot, so not unique
    public DateTime MeasuredAt { get; set; }     // device time (UTC)
    public DateTime ReceivedAt { get; set; }     // server time (UTC)
    public string PayloadHash { get; set; } = ""; // lets a retry prove "identical payload" (200) vs "same id, new content" (409)

    public Device? Device { get; set; }
    public PatientProfile Patient { get; set; } = null!;
    public ICollection<MeasurementValue> Values { get; set; } = new List<MeasurementValue>();
    public ICollection<RiskAssessment> Assessments { get; set; } = new List<RiskAssessment>();
}

public class MeasurementValue
{
    public long Id { get; set; }
    public long MeasurementId { get; set; }
    public int MeasurementTypeId { get; set; }
    public decimal Value { get; set; } // canonical unit; original unit is not stored (ERD v2 section 7)

    public Measurement Measurement { get; set; } = null!;
    public MeasurementType MeasurementType { get; set; } = null!;
}
