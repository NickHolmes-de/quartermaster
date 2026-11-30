using System.Globalization;

namespace Quartermaster.Voice.Llm;

/// <summary>
/// The figures a query returns, rounded and written as they are to be spoken (docs/voice.md "The Ledger's Queries as
/// Tools", CLOUD-10), so that the LLM rounds nothing: an amount of aUEC to three significant figures (12,437 is
/// 12,400, and 845 stays 845), hours to one decimal place, and a share of the tank to a whole percent.
/// </summary>
public static class Figures
{
    /// <summary>An amount of aUEC, or a rate in aUEC per hour, to three significant figures, with thousands' commas.</summary>
    public static string Aeuc(double amount)
    {
        if (amount == 0)
        {
            return "0";
        }

        var magnitude = (int)Math.Floor(Math.Log10(Math.Abs(amount)));
        var scale = Math.Pow(10, magnitude - 2);
        var rounded = scale >= 1 ? Math.Round(amount / scale, MidpointRounding.AwayFromZero) * scale : Math.Round(amount, MidpointRounding.AwayFromZero);
        return ((long)rounded).ToString("#,0", CultureInfo.InvariantCulture);
    }

    /// <summary>Hours to one decimal place: <c>0.6</c>.</summary>
    public static string Hours(double hours) => Unsigned(Math.Round(hours, 1, MidpointRounding.AwayFromZero)).ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>
    /// A share of the tank, given as a fraction, to a whole percent: <c>12%</c>, and <c>-12%</c> below 0, a tank that
    /// would run dry. A share that rounds to 0 is <c>0%</c>, never <c>-0%</c>.
    /// </summary>
    public static string Share(double fraction) => Unsigned(Math.Round(fraction * 100, MidpointRounding.AwayFromZero)).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>A value rounded to 0 from below as plain 0, which formats with no minus sign.</summary>
    private static double Unsigned(double rounded) => rounded == 0 ? 0 : rounded;

    /// <summary>
    /// A time in minutes as it is to be spoken: "under a minute", whole minutes up to 90 (<c>1 minute</c>,
    /// <c>12 minutes</c>), else hours to one decimal place (<c>2.5 hours</c>).
    /// </summary>
    public static string Duration(double minutes)
    {
        if (minutes < 1)
        {
            return "under a minute";
        }

        var whole = (long)Math.Round(minutes, MidpointRounding.AwayFromZero);
        return whole switch
        {
            1 => "1 minute",
            <= 90 => string.Create(CultureInfo.InvariantCulture, $"{whole} minutes"),
            _ => Hours(minutes / 60) + " hours",
        };
    }

    /// <summary>A whole count, as digits: <c>4</c>.</summary>
    public static string Count(long count) => count.ToString(CultureInfo.InvariantCulture);
}
