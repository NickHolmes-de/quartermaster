namespace Quartermaster.Game.Input;

/// <summary>Down and up at once.</summary>
internal sealed record Tap;

/// <summary>Two taps in quick succession.</summary>
internal sealed record DoubleTap;

/// <summary>Down while the key is held, up when it is let go.</summary>
internal sealed record Hold;

/// <summary>Down for <paramref name="Time"/>, then up.</summary>
internal sealed record HoldFor(TimeSpan Time);

/// <summary>
/// How a game action is pressed: one of four, and only a <see cref="HoldFor"/> has a hold time.
/// </summary>
internal union Press(Tap, DoubleTap, Hold, HoldFor)
{
    /// <summary>
    /// The press that suits the game's activation mode, as the default press type: a double-tap for
    /// the double-tap modes, a hold for the hold modes, a hold past the threshold for the delayed modes, and
    /// a tap otherwise. A delayed mode the table does not know, such as one a patch adds, gets a tap.
    /// </summary>
    public static Press For(string activationMode) => activationMode switch
    {
        "double_tap" or "double_tap_nonblocking" => new DoubleTap(),
        "hold" or "hold_no_retrigger" or "hold_toggle" or "all" => new Hold(),
        _ when PressTimings.DelayedThresholds.TryGetValue(activationMode, out var threshold) =>
            new HoldFor(threshold + PressTimings.DelayMargin),
        _ => new Tap(),
    };
}

/// <summary>
/// The timings a press is sent with, from the game's activation modes in its default profile.
/// </summary>
internal static class PressTimings
{
    /// <summary>
    /// How long a tap holds the key down: well within 0.15 s, the shortest release threshold (<c>tap_quicker</c>),
    /// and long enough that a frame sees it.
    /// </summary>
    public static readonly TimeSpan TapHold = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// How long the modifiers are down before the key, so that the game sees them held when the key goes down.
    /// </summary>
    public static readonly TimeSpan ModifierLead = TimeSpan.FromMilliseconds(20);

    /// <summary>The gap between the two taps of a double-tap.</summary>
    public static readonly TimeSpan DoubleTapGap = TimeSpan.FromMilliseconds(50);

    /// <summary>How long a hold for a delayed mode holds the key past the mode's threshold.</summary>
    public static readonly TimeSpan DelayMargin = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The delayed activation modes, each with how long the key must be down before the game acts
    /// (<c>pressTriggerThreshold</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, TimeSpan> DelayedThresholds { get; } = new Dictionary<string, TimeSpan>(StringComparer.Ordinal)
    {
        ["delayed_press"] = TimeSpan.FromSeconds(0.25),
        ["delayed_press_quicker"] = TimeSpan.FromSeconds(0.15),
        ["delayed_press_medium"] = TimeSpan.FromSeconds(0.5),
        ["delayed_press_long"] = TimeSpan.FromSeconds(1.5),
        ["delayed_hold"] = TimeSpan.FromSeconds(0.25),
        ["delayed_hold_long"] = TimeSpan.FromSeconds(1.5),
        ["delayed_hold_no_retrigger"] = TimeSpan.FromSeconds(0.15),
    };
}
