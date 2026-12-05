namespace Quartermaster.Game.Input;

/// <summary>
/// The steps that send a press of a key with its modifiers, with the timings of <see cref="PressTimings"/>
/// (docs/bindings.md "Press Types"). The modifiers go down first, in their order, and up last, in reverse.
/// </summary>
internal static class InputSequence
{
    /// <summary>The steps of a tap, a double-tap or a hold for a set time.</summary>
    /// <exception cref="ArgumentException">The press is a <see cref="Hold"/>, which is sent as <see cref="Down"/> and <see cref="Up"/>.</exception>
    public static IReadOnlyList<InputStep> For(SendableKey key, Press press)
    {
        var steps = Down(key);
        switch (press)
        {
            case Tap:
                steps.Add(InputStep.Pause(PressTimings.TapHold));
                break;
            case DoubleTap:
                steps.Add(InputStep.Pause(PressTimings.TapHold));
                steps.Add(InputStep.KeyUp(key.Key));
                steps.Add(InputStep.Pause(PressTimings.DoubleTapGap));
                steps.Add(InputStep.KeyDown(key.Key));
                steps.Add(InputStep.Pause(PressTimings.TapHold));
                break;
            case HoldFor(var time):
                steps.Add(InputStep.Pause(time));
                break;
            case Hold:
                throw new ArgumentException("A hold is sent as its down and its up.", nameof(press));
        }

        steps.AddRange(Up(key));
        return steps;
    }

    /// <summary>The steps that put the key down: its modifiers, a moment for the game to see them, then the key.</summary>
    public static List<InputStep> Down(SendableKey key)
    {
        var steps = key.Modifiers.Select(InputStep.KeyDown).ToList();
        if (steps.Count > 0)
        {
            steps.Add(InputStep.Pause(PressTimings.ModifierLead));
        }

        steps.Add(InputStep.KeyDown(key.Key));
        return steps;
    }

    /// <summary>The steps that let the key go: the key, then its modifiers in reverse.</summary>
    public static List<InputStep> Up(SendableKey key)
    {
        var steps = new List<InputStep> { InputStep.KeyUp(key.Key) };
        steps.AddRange(key.Modifiers.Reverse().Select(InputStep.KeyUp));
        return steps;
    }
}
