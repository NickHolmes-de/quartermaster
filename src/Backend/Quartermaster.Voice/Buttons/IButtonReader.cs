namespace Quartermaster.Voice.Buttons;

/// <summary>
/// Reads the picked push-to-talk buttons on a thread of its own while push-to-talk runs
/// (docs/voice-listening.md "Reading the Button"), so that a test stands in for Raw Input.
/// </summary>
public interface IButtonReader
{
    /// <summary>
    /// Starts reading <paramref name="buttons"/>, and hands each of their events to <paramref name="changed"/>, on the
    /// reader's thread, until <see cref="StopReading"/>.
    /// </summary>
    void Start(PushToTalkButtons buttons, Action<ButtonEvent> changed);

    /// <summary>Stops reading and ends the reader's thread; nothing is read once it returns.</summary>
    void StopReading();
}
