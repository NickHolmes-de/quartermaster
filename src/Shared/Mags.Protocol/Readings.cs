using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>A kind of fuel a reading names, written as its camelCase name.</summary>
[JsonConverter(typeof(FuelNameConverter))]
public enum FuelName
{
    Hydrogen,
    Quantum,
}

/// <summary>
/// What the trip's callout would say of one kind of fuel (docs/voice-callouts.md "Fuel for the Trip"), written as its
/// camelCase name.
/// </summary>
[JsonConverter(typeof(TripVerdictConverter))]
public enum TripVerdict
{
    /// <summary>Both the usual leg and the one that used the most leave fuel: the callout says nothing.</summary>
    Enough,

    /// <summary>Only the leg that used the most would run the tank dry.</summary>
    Tight,

    /// <summary>A usual leg would run the tank dry.</summary>
    NotEnough,
}

/// <summary>
/// The fuel the next leg usually takes of one kind, against the tank (docs/overlay.md "Trip Fuel"), each share a fraction
/// of the tank.
/// </summary>
/// <param name="Legs">How many legs of the route in this ship it is drawn from, three or more.</param>
/// <param name="UsualShare">The median of those legs' fuel.</param>
/// <param name="LeftAfterUsual">What the tank would hold after the median; below 0 when it would run dry.</param>
/// <param name="MostShare">The most any of the legs used.</param>
/// <param name="LeftAfterMost">What the tank would hold after the most; below 0 when it would run dry.</param>
/// <param name="Verdict">What the callout would say of it.</param>
public sealed record TripFuelKind(FuelName Kind, int Legs, double UsualShare, double LeftAfterUsual, double MostShare, double LeftAfterMost, TripVerdict Verdict)
{
    /// <summary>The verdict for what is left after the median and after the most, as the callout's rule gives it.</summary>
    public static TripVerdict VerdictOf(double leftAfterUsual, double leftAfterMost) =>
        leftAfterUsual < 0 ? TripVerdict.NotEnough : leftAfterMost < 0 ? TripVerdict.Tight : TripVerdict.Enough;
}

/// <summary>A run's activity (docs/ledger-runs.md "The Activities"), written as its camelCase name.</summary>
[JsonConverter(typeof(ActivityNameConverter))]
public enum ActivityName
{
    Contract,
    Trade,
    Mining,
    Salvage,
}

/// <summary>The open run started last: its activity, its costs so far in aUEC, and its age in whole minutes.</summary>
public sealed record OpenRunReading(ActivityName Activity, long Spent, int Minutes);

/// <summary>The last run closed in this session: its activity and its profit in aUEC, below 0 for a loss.</summary>
public sealed record LastRunReading(ActivityName Activity, long Profit);

/// <summary>Writes an <see cref="ActivityName"/> as its camelCase name, and reads no number.</summary>
internal sealed class ActivityNameConverter() : JsonStringEnumConverter<ActivityName>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="FuelName"/> as its camelCase name, and reads no number.</summary>
internal sealed class FuelNameConverter() : JsonStringEnumConverter<FuelName>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="TripVerdict"/> as its camelCase name, and reads no number.</summary>
internal sealed class TripVerdictConverter() : JsonStringEnumConverter<TripVerdict>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
