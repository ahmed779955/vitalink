using Vitalink.Application.Measurements;
using Xunit;

namespace Vitalink.Tests.Measurements;

/// <summary>Unit normalization (docs/03): only F -> C and mmol/L -> mg/dL, everything else rejected.</summary>
public class UnitConverterTests
{
    [Theory]
    [InlineData(98.6, 37.0)]
    [InlineData(104.0, 40.0)]
    [InlineData(32.0, 0.0)]
    public void Fahrenheit_is_converted_to_celsius(decimal f, decimal expected)
    {
        var result = UnitConverter.ConvertToCanonical(f, "F", "C");
        Assert.NotNull(result);
        Assert.Equal(expected, Math.Round(result!.Value, 2));
    }

    [Fact]
    public void Degree_sign_fahrenheit_is_accepted_too()
        => Assert.Equal(37m, Math.Round(UnitConverter.ConvertToCanonical(98.6m, "°F", "C")!.Value, 2));

    [Theory]
    [InlineData(5.5, 99.088)]
    [InlineData(1.0, 18.016)]
    public void Glucose_mmol_per_litre_is_converted_to_mg_per_dl(decimal mmol, decimal expected)
    {
        var result = UnitConverter.ConvertToCanonical(mmol, "mmol/L", "mg/dL");
        Assert.NotNull(result);
        Assert.Equal(expected, result!.Value);
    }

    [Theory]
    [InlineData("bpm", "bpm", 85)]
    [InlineData("BPM", "bpm", 85)]        // case-insensitive
    [InlineData(" mmHg ", "mmHg", 120)]   // trimmed
    [InlineData("%", "%", 97)]
    public void Matching_unit_passes_through_unchanged(string input, string canonical, decimal value)
        => Assert.Equal(value, UnitConverter.ConvertToCanonical(value, input, canonical));

    [Theory]
    [InlineData("kg", "bpm")]
    [InlineData("C", "bpm")]
    [InlineData("mmol/L", "mg/dL ")] // trailing space on the canonical unit is not a supported conversion
    [InlineData("", "bpm")]
    public void Unsupported_units_are_rejected_not_guessed(string input, string canonical)
        => Assert.Null(UnitConverter.ConvertToCanonical(37m, input, canonical));
}
