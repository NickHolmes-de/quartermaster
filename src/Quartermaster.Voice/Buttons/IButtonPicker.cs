namespace Quartermaster.Voice.Buttons;

/// <summary>
/// Waits for the one press that picks a button (docs/voice-listening.md "Picking a Button"), so that a test stands in
/// for Raw Input.
/// </summary>
public interface IButtonPicker
{
    /// <summary>The first key or controller button that goes down within <paramref name="wait"/>; null when none does.</summary>
    Task<PickedButton?> PickAsync(TimeSpan wait, CancellationToken cancellation);
}
