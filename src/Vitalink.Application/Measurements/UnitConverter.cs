namespace Vitalink.Application.Measurements;

/// <summary>
/// Values are normalized to the canonical unit of their measurement type before storage;
/// the original unit is not kept (ERD v2 section 7). Supported conversions only:
/// F -> C, mmol/L -> mg/dL. Anything else is rejected, never guessed.
/// </summary>
public static class UnitConverter
{
    public const decimal MmolToMgDlFactor = 18.016m;

    /// <summary>Returns the value in the canonical unit, or null when the unit is unsupported.</summary>
    public static decimal? ConvertToCanonical(decimal value, string inputUnit, string canonicalUnit)
    {
        var u = inputUnit.Trim();
        if (string.Equals(u, canonicalUnit, StringComparison.OrdinalIgnoreCase))
            return value;

        return (u, canonicalUnit) switch
        {
            ("F", "C") or ("°F", "C") => Math.Round((value - 32m) * 5m / 9m, 3),
            ("mmol/L", "mg/dL") => Math.Round(value * MmolToMgDlFactor, 3),
            _ => null
        };
    }
}
