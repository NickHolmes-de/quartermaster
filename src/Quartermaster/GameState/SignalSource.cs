namespace Quartermaster.GameState;

/// <summary>
/// Where a signal's value came from, from least to most trusted.
/// </summary>
internal enum SignalSource
{
    /// <summary>What the actions the input queue sent imply.</summary>
    Assumed,

    /// <summary>The game's process and its <c>Game.log</c>.</summary>
    Game,

    /// <summary>The game's local telemetry service.</summary>
    Telemetry,
}
