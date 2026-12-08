namespace Mags.Voice.Buttons;

/// <summary>
/// Waits for the one press that picks a button, and names a button picked (docs/voice-listening.md "Picking a
/// Button"), so that a test stands in for Raw Input.
/// </summary>
public interface IButtonPicker
{
    /// <summary>
    /// The first key or controller button that goes down within <paramref name="wait"/> while
    /// <paramref name="taking"/> says presses are taken; null when none does. A press while it says not is dropped,
    /// kept nowhere (DATA-26).
    /// </summary>
    Task<PickedButton?> PickAsync(TimeSpan wait, Func<bool> taking, CancellationToken cancellation);

    /// <summary>
    /// The name of <paramref name="button"/>, as a pick gives it: shown to the player, never logged.
    /// </summary>
    string Name(PushToTalkButton button);
}
