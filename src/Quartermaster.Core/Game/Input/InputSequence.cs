using System.Globalization;

namespace Quartermaster.Game.Input;

public enum InputStepKind
{
    Down,
    Up,
    Wait,
}

/// <summary>
/// One step of a press: a key down, a key up, or a wait.
/// </summary>
public readonly record struct InputStep(InputStepKind Kind, ScanCode Key, TimeSpan Wait)
{
    public static InputStep KeyDown(ScanCode key) => new(InputStepKind.Down, key, TimeSpan.Zero);

    public static InputStep KeyUp(ScanCode key) => new(InputStepKind.Up, key, TimeSpan.Zero);

    public static InputStep Pause(TimeSpan wait) => new(InputStepKind.Wait, default, wait);

    /// <summary><c>lalt down</c>, <c>n up</c>, <c>wait 50 ms</c>.</summary>
    public override string ToString() => Kind switch
    {
        InputStepKind.Down => $"{Key.Name} down",
        InputStepKind.Up => $"{Key.Name} up",
        _ => string.Create(CultureInfo.InvariantCulture, $"wait {Wait.TotalMilliseconds:0} ms"),
    };
}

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
