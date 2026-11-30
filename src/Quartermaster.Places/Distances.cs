using System.Globalization;

namespace Quartermaster.Places;

/// <summary>
/// A distance as it is to be spoken: kilometres to two significant figures, with thousands' commas, and millions
/// of kilometres in words (docs/locations.md "Distances", CLOUD-10), so that the LLM rounds nothing.
/// </summary>
public static class Distances
{
    /// <summary>
    /// <paramref name="metres"/> as kilometres to two significant figures: <c>780 km</c>, <c>1,200 km</c>,
    /// <c>1.2 million km</c>.
    /// </summary>
    public static string Kilometres(double metres)
    {
        var kilometres = Math.Abs(metres) / 1000;
        if (kilometres == 0)
        {
            return "0 km";
        }

        var rounded = TwoFigures(kilometres);
        return rounded >= 1_000_000
            ? Format(TwoFigures(rounded / 1_000_000)) + " million km"
            : Format(rounded) + " km";
    }

    private static double TwoFigures(double value)
    {
        var magnitude = (int)Math.Floor(Math.Log10(value));
        var scale = Math.Pow(10, magnitude - 1);
        var rounded = Math.Round(value / scale, MidpointRounding.AwayFromZero) * scale;
        return Math.Round(rounded, Math.Clamp(1 - magnitude, 0, 15));
    }

    private static string Format(double value) => value.ToString("#,0.##########", CultureInfo.InvariantCulture);
}
