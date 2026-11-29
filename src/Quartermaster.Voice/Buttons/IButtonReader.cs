namespace Quartermaster.Voice.Buttons;

/// <summary>
/// Reads the picked push-to-talk buttons on a thread of its own while voice is on (docs/voice.md "Reading the
/// Button"), so that a test stands in for Raw Input.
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

/// <summary>A button picked, with the name the console shows the player and never logs.</summary>
public sealed record PickedButton(PushToTalkButton Button, string Name);

/// <summary>
/// Waits for the one press that picks a button (docs/voice.md "Picking a Button"), so that a test stands in for
/// Raw Input.
/// </summary>
public interface IButtonPicker
{
    /// <summary>The first key or controller button that goes down within <paramref name="wait"/>; null when none does.</summary>
    Task<PickedButton?> PickAsync(TimeSpan wait, CancellationToken cancellation);
}

/// <summary>How a press of the mute key went (docs/voice.md "Muting the Chat").</summary>
public enum MuteOutcome
{
    /// <summary>The key went down.</summary>
    Sent,

    /// <summary>The key is bound to an action in the game, so it was not sent, since holding it would act in the game.</summary>
    BoundInGame,

    /// <summary>Windows refused the key, or the setting names no key the app can send.</summary>
    Refused,
}

/// <summary>Holds the voice chat's push-to-mute key while a private press is held, so that a test stands in for <c>SendInput</c>.</summary>
public interface IChatMute
{
    /// <summary>Puts the mute key down.</summary>
    MuteOutcome Down();

    /// <summary>Lets the mute key up; nothing when it is not down.</summary>
    void Up();
}
