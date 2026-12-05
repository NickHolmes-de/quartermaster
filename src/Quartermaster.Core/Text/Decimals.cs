using System.Globalization;

namespace Quartermaster.Text;

/// <summary>
/// A figure written to a fixed number of decimal places, by one rule for the console report and the voice, so that a
/// figure printed and the same figure spoken never differ in their last digit (docs/ledger-measures.md "aUEC per Hour"). The
/// value is rounded as the decimal it reads as, half away from zero, so that 0.35 is 0.4: rounding the binary value
/// instead (0.34999…) would give 0.3. A value that rounds to 0 is written without a minus sign.
/// </summary>
public static class Decimals
{
    /// <summary><paramref name="value"/> to <paramref name="places"/> decimal places: <c>Fixed(1.15, 1)</c> is <c>1.2</c>.</summary>
    public static string Fixed(double value, int places)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(places);
        var format = places == 0 ? "0" : "0." + new string('0', places);
        if (!double.IsFinite(value) || Math.Abs(value) >= 1e15)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        // The shortest text that reads back as the value, 0.35 and not 0.34999…, is the decimal it reads as.
        var shortest = decimal.Parse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        var rounded = Math.Round(shortest, places, MidpointRounding.AwayFromZero);
        return (rounded == 0 ? 0m : rounded).ToString(format, CultureInfo.InvariantCulture);
    }
}
