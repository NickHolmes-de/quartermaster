using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// An overlay panel the player can place or switch (docs/overlay.md "The Panels"), written as its camelCase name. The
/// protocol names each, so that the background app keeps an entry only for a panel it names (LOCAL-16).
/// </summary>
[JsonConverter(typeof(PanelNameConverter))]
public enum PanelName
{
    /// <summary>The app's state, and the Status page's lines in the interactive mode.</summary>
    Status,

    /// <summary>What voice heard and said, as it happens.</summary>
    Voice,

    /// <summary>The history and the field for a typed question, in the interactive mode only.</summary>
    Conversation,

    /// <summary>The minutes of hydrogen left at this burn.</summary>
    Hydrogen,

    /// <summary>The fuel the next leg usually takes, against the tank.</summary>
    TripFuel,

    /// <summary>This session's aUEC per hour, the open run's costs and the last run's result.</summary>
    Earnings,
}

/// <summary>The corner of the game's monitor a panel's place is held from, written as its camelCase name.</summary>
[JsonConverter(typeof(PanelCornerConverter))]
public enum PanelCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// A panel's entry as the settings hold it (docs/overlay.md "Placing a Panel"): whether it is
/// <paramref name="Shown"/> in the always-on mode, and its place, the <paramref name="Corner"/> nearest it and its
/// distance from that corner as a share of the working area's width (<paramref name="X"/>) and height
/// (<paramref name="Y"/>), each from 0 to 1.
/// </summary>
public sealed record PanelEntry(PanelName Panel, bool Shown, PanelCorner Corner, double X, double Y)
{
    /// <summary>
    /// Whether the entry is one the app keeps (LOCAL-16): a panel the protocol names, one of the four corners, and
    /// shares of the monitor from 0 to 1.
    /// </summary>
    /// <remarks>A share that is not a number fails both comparisons, so it is refused too.</remarks>
    public bool IsValid() => Enum.IsDefined(Panel) && Enum.IsDefined(Corner) && X is >= 0 and <= 1 && Y is >= 0 and <= 1;
}

/// <summary>Writes a <see cref="PanelName"/> as its camelCase name, and reads no number.</summary>
internal sealed class PanelNameConverter() : JsonStringEnumConverter<PanelName>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes a <see cref="PanelCorner"/> as its camelCase name, and reads no number.</summary>
internal sealed class PanelCornerConverter() : JsonStringEnumConverter<PanelCorner>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
