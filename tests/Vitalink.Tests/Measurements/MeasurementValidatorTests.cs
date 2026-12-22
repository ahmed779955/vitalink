using Vitalink.Application.Measurements;
using Xunit;

namespace Vitalink.Tests.Measurements;

/// <summary>
/// Ingestion validation rules from docs/05. Pure logic: no database, no HTTP.
/// </summary>
public class MeasurementValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

    private static Dictionary<string, TypeInfo> Types() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["HeartRate"] = new(1, "HeartRate", "bpm", 0, 300),
        ["SpO2"] = new(2, "SpO2", "%", 0, 100),
        ["Temperature"] = new(3, "Temperature", "C", 20, 45),
        ["BloodGlucose"] = new(4, "BloodGlucose", "mg/dL", 0, 1000)
    };

    private static MeasurementValidator Validator() => new(new FixedTimeProvider(Now));

    private static IngestMeasurementRequest Request(params (string Type, double Value, string Unit)[] values) =>
        new(Guid.NewGuid(), "SIM-001", "Simulator", 1, Now.UtcDateTime.AddMinutes(-1),
            values.Select(v => new MeasurementValueInput(v.Type, v.Value, v.Unit)).ToList());

    [Fact]
    public void A_plausible_batch_is_valid_and_values_are_canonical()
    {
        var errors = Validator().Validate(
            Request(("HeartRate", 85, "bpm"), ("SpO2", 97, "%")), Types(), out var converted);

        Assert.Empty(errors);
        Assert.Equal(2, converted.Count);
        Assert.Equal(85m, converted[0].Value);
        Assert.Equal(97m, converted[1].Value);
    }

    [Fact]
    public void Fahrenheit_temperature_arrives_in_celsius()
    {
        var errors = Validator().Validate(Request(("Temperature", 98.6, "F")), Types(), out var converted);

        Assert.Empty(errors);
        Assert.Equal(37m, Math.Round(converted.Single().Value, 2));
    }

    [Fact]
    public void An_empty_batch_is_rejected()
    {
        var errors = Validator().Validate(
            new IngestMeasurementRequest(Guid.NewGuid(), "SIM-001", "Simulator", null, Now.UtcDateTime, new()),
            Types(), out _);

        Assert.Contains(errors, e => e.Field == "values");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_numbers_are_rejected(double value)
    {
        var errors = Validator().Validate(Request(("HeartRate", value, "bpm")), Types(), out _);
        Assert.Contains(errors, e => e.Error.Contains("finite"));
    }

    [Fact]
    public void Unknown_measurement_type_is_rejected()
    {
        var errors = Validator().Validate(Request(("BloodPressure", 120, "mmHg")), Types(), out _);
        Assert.Contains(errors, e => e.Field.EndsWith(".type") && e.Error.Contains("unknown"));
    }

    [Fact]
    public void The_same_type_twice_in_one_batch_is_rejected()
    {
        var errors = Validator().Validate(Request(("SpO2", 97, "%"), ("spo2", 96, "%")), Types(), out _);
        Assert.Contains(errors, e => e.Error.Contains("duplicate type"));
    }

    [Fact]
    public void Unsupported_unit_is_rejected()
    {
        var errors = Validator().Validate(Request(("HeartRate", 85, "kg")), Types(), out _);
        Assert.Contains(errors, e => e.Field.EndsWith(".unit") && e.Error.Contains("not supported"));
    }

    [Theory]
    [InlineData("SpO2", 101)]     // above sensor sanity max
    [InlineData("SpO2", -1)]      // below sensor sanity min
    [InlineData("Temperature", 60)]
    public void Values_outside_the_sensor_sanity_range_are_rejected(string type, double value)
    {
        var errors = Validator().Validate(Request((type, value, type == "SpO2" ? "%" : "C")), Types(), out _);
        Assert.Contains(errors, e => e.Error.Contains("sensor-sanity"));
    }

    [Fact]
    public void A_timestamp_more_than_five_minutes_in_the_future_is_rejected()
    {
        var req = Request(("SpO2", 97, "%")) with { MeasuredAtUtc = Now.UtcDateTime.AddMinutes(10) };
        var errors = Validator().Validate(req, Types(), out _);
        Assert.Contains(errors, e => e.Field == "measuredAtUtc" && e.Error.Contains("future"));
    }

    [Fact]
    public void A_timestamp_older_than_thirty_days_is_rejected()
    {
        var req = Request(("SpO2", 97, "%")) with { MeasuredAtUtc = Now.UtcDateTime.AddDays(-31) };
        var errors = Validator().Validate(req, Types(), out _);
        Assert.Contains(errors, e => e.Field == "measuredAtUtc" && e.Error.Contains("older"));
    }

    [Fact]
    public void A_slightly_fast_device_clock_is_tolerated()
    {
        var req = Request(("SpO2", 97, "%")) with { MeasuredAtUtc = Now.UtcDateTime.AddMinutes(2) };
        Assert.Empty(Validator().Validate(req, Types(), out _));
    }

    [Fact]
    public void More_than_twenty_values_in_one_batch_is_rejected()
    {
        var types = Enumerable.Range(0, 21).Select(i => ($"T{i}", 1.0, "x")).ToArray();
        var errors = Validator().Validate(Request(types), Types(), out _);
        Assert.Contains(errors, e => e.Error.Contains("at most 20"));
    }

    internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
