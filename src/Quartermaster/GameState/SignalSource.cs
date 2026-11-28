namespace Quartermaster.GameState;

/// <summary>
/// A trust slot of a signal, from least to most trusted. It is a slot, not an origin: the layer keeps one value
/// in each, and a source may write a slot other than its own.
/// </summary>
internal enum SignalSource
{
    /// <summary>
    /// What the actions the input queue sent imply, and the slot a source writes when it falls back to a start
    /// state or hands its last state over, as <c>Game.log</c> does for a ship just called and telemetry does when
    /// it releases a signal with actions.
    /// </summary>
    Assumed,

    /// <summary>
    /// The game's process and its <c>Game.log</c>, which share this slot for <c>game_status</c>, since the process
    /// claims it.
    /// </summary>
    Game,

    /// <summary>The game's local telemetry service.</summary>
    Telemetry,
}
