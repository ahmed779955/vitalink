using Vitalink.Domain.Entities;

namespace Vitalink.Application.Measurements;

public record TypeInfo(int Id, string Code, string CanonicalUnit, decimal? Min, decimal? Max);

/// <summary>
/// Pure validation for ingestion batches (unit-testable without a database).
/// Checks shape, units, finiteness, sensor-sanity ranges and the accepted time window.
/// </summary>
public class MeasurementValidator
{
    private readonly TimeProvider _time;
    public int MaxFutureMinutes { get; set; } = 5;  // config: devices with a slightly fast clock
    public int MaxPastDays { get; set; } = 30;

    public MeasurementValidator(TimeProvider time) => _time = time;

    /// <summary>Returns a list of (field, message); empty = valid. Converted values are returned via out.</summary>
    public List<(string Field, string Error)> Validate(
        IngestMeasurementRequest req, IReadOnlyDictionary<string, TypeInfo> typesByCode,
        out List<(TypeInfo Type, decimal Value)> converted)
    {
        var errors = new List<(string, string)>();
        converted = new List<(TypeInfo, decimal)>();

        if (req.Values == null || req.Values.Count == 0)
            errors.Add(("values", "at least one value is required"));
        if (req.Values is { Count: > 20 })
            errors.Add(("values", "batch size must be at most 20"));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < (req.Values?.Count ?? 0); i++)
        {
            var v = req.Values![i];
            var field = $"values[{i}].value";
            if (double.IsNaN(v.Value) || double.IsInfinity(v.Value))
            {
                errors.Add((field, "must be a finite number"));
                continue;
            }
            if (!typesByCode.TryGetValue(v.Type, out var type))
            {
                errors.Add(($"values[{i}].type", $"unknown measurement type '{v.Type}'"));
                continue;
            }
            if (!seen.Add(type.Code))
            {
                errors.Add(($"values[{i}].type", $"duplicate type '{v.Type}' in the same batch"));
                continue;
            }
            var canonical = UnitConverter.ConvertToCanonical((decimal)v.Value, v.Unit, type.CanonicalUnit);
            if (canonical == null)
            {
                errors.Add(($"values[{i}].unit", $"unit '{v.Unit}' is not supported for {v.Type}"));
                continue;
            }
            if ((type.Min.HasValue && canonical < type.Min.Value) || (type.Max.HasValue && canonical > type.Max.Value))
            {
                errors.Add((field, $"outside sensor-sanity range [{type.Min}-{type.Max}]"));
                continue;
            }
            converted.Add((type, canonical.Value));
        }

        var now = _time.GetUtcNow().UtcDateTime;
        if (req.MeasuredAtUtc > now.AddMinutes(MaxFutureMinutes))
            errors.Add(("measuredAtUtc", "cannot be more than 5 minutes in the future"));
        if (req.MeasuredAtUtc < now.AddDays(-MaxPastDays))
            errors.Add(("measuredAtUtc", "cannot be older than 30 days"));

        return errors;
    }
}
