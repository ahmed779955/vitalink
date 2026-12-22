using System.ComponentModel.DataAnnotations;

namespace Vitalink.Application.Measurements;

public record MeasurementValueInput(
    [property: Required] string Type,
    [property: Required] double Value,
    [property: Required] string Unit);

public record IngestMeasurementRequest(
    [property: Required] Guid EventId,
    [property: Required] string DeviceSerial,
    [property: RegularExpression("Device|Simulator|Manual")] string Source,
    int? Sequence,
    [property: Required] DateTime MeasuredAtUtc,
    [property: Required, MinLength(1)] List<MeasurementValueInput> Values);

public record IngestResponse(
    long MeasurementId, Guid EventId, bool Duplicate, string? RiskLevel, Guid? AlertId);

public record MeasurementTypeDto(string Code, string DisplayName, string Unit);

public record MeasurementValueDto(string Type, decimal Value, string Unit);

public record MeasurementListItem(
    long MeasurementId, DateTime MeasuredAtUtc, string Source,
    IReadOnlyList<MeasurementValueDto> Values, string? RiskLevel);

public record LatestValuesDto(
    DateTime? MeasuredAtUtc, string? LatestRiskLevel, IReadOnlyList<MeasurementValueDto> Values);

public record SeriesPoint(DateTime T, decimal V);
public record SeriesDto(string Type, string Unit, IReadOnlyList<SeriesPoint> Points);
