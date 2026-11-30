namespace Quartermaster.Game.Input;

/// <summary>
/// Whether the input queue sent a press, or why not (docs/bindings.md "Focus"), so that a caller can tell the
/// player which.
/// </summary>
public enum SendOutcome
{
    /// <summary>Sent: as scan codes, or taken by the telemetry service.</summary>
    Sent,

    /// <summary>The game's window did not have the focus (GAME-12).</summary>
    NoFocus,

    /// <summary>The action has no keyboard binding.</summary>
    NotBound,

    /// <summary>The action's key can't be sent as a scan code, such as a mouse button.</summary>
    NoScanCode,

    /// <summary>The action is not in the bindings table.</summary>
    NotInTable,

    /// <summary>Windows refused the input, or the game's telemetry service refused the action or failed.</summary>
    Refused,
}
