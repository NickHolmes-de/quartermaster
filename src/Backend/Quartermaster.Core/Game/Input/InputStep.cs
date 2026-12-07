using System.Globalization;

namespace Quartermaster.Game.Input;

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
