using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// What a press of the overlay's hotkey did in the UI (docs/overlay.md "Interactive"), a fixed set, so that the app's log
/// says where a press that opened nothing stopped, with no detail of the game or the PC (DATA-5). Written as its
/// camelCase name.
/// </summary>
[JsonConverter(typeof(ModeOutcomeConverter))]
public enum ModeOutcome
{
    /// <summary>The interactive mode opened.</summary>
    Opened,

    /// <summary>The interactive mode closed.</summary>
    Closed,

    /// <summary>The press was ignored, since the overlay is not shown.</summary>
    OverlayNotShown,

    /// <summary>The mode closed again at once, since its backdrop did not show.</summary>
    BackdropNotShown,

    /// <summary>The mode closed again at once, since no window of the overlay took the front.</summary>
    FrontNotTaken,

    /// <summary>The press was ignored, since the front window could not be watched, so that the overlay is not shown.</summary>
    FrontNotWatched,
}

/// <summary>Writes a <see cref="ModeOutcome"/> as its camelCase name, and reads no number.</summary>
internal sealed class ModeOutcomeConverter() : JsonStringEnumConverter<ModeOutcome>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
