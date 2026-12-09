using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// Why the overlay's hotkey picked was not kept, or one kept was let go (GAME-19): a fixed set the page puts into
/// words, written as its camelCase name.
/// </summary>
[JsonConverter(typeof(HotkeyRefusalConverter))]
public enum HotkeyRefusal
{
    /// <summary>Not a combination a hotkey may be (<see cref="Hotkey.IsAllowed"/>).</summary>
    NotAllowed,

    /// <summary>An action in the game is bound to it, which would stop working while the app holds it.</summary>
    BoundInGame,

    /// <summary>
    /// A modifier it holds is bound alone in the game, whose action a press would set off, since the modifier goes down
    /// first.
    /// </summary>
    ModifierBoundInGame,

    /// <summary>Another program holds it as a hotkey of its own.</summary>
    TakenByAnotherProgram,

    /// <summary>Windows refused it for another reason, or the app's window was not there to hold it.</summary>
    NotRegistered,
}

/// <summary>Writes a <see cref="HotkeyRefusal"/> as its camelCase name, and reads no number.</summary>
internal sealed class HotkeyRefusalConverter() : JsonStringEnumConverter<HotkeyRefusal>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
