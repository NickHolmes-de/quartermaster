namespace Quartermaster.Voice.Llm;

/// <summary>A figure's unit, which decides how it is rounded and written, as <see cref="Figures"/> writes every figure the tools send.</summary>
public enum StoreUnit
{
    None,

    /// <summary>aUEC, or aUEC per hour, to three significant figures.</summary>
    Aeuc,

    /// <summary>Hours to one decimal place.</summary>
    Hours,

    /// <summary>A share of a tank, given as a fraction, to a whole percent.</summary>
    Share,

    /// <summary>Kilometres to two significant figures.</summary>
    Kilometres,

    /// <summary>A whole count.</summary>
    Count,

    /// <summary>SCU, to at most two decimal places, without trailing zeros.</summary>
    Scu,

    /// <summary>A shield's points, or points a second, to three significant figures.</summary>
    Points,

    /// <summary>A quantum drive's speed in km/s, to three significant figures.</summary>
    KilometresPerSecond,

    /// <summary>Seconds to one decimal place.</summary>
    Seconds,

    /// <summary>Minutes to one decimal place.</summary>
    Minutes,

    /// <summary>A ratio a query works out, such as one ship's shields over another's, to one decimal place.</summary>
    Times,

    /// <summary>A temperature in °C to one decimal place, said as degrees.</summary>
    Degrees,

    /// <summary>A temperature in °C to a whole number, said as degrees.</summary>
    DegreesWhole,

    /// <summary>A heart rate in whole beats a minute.</summary>
    BeatsPerMinute,
}
