namespace Quartermaster.Voice.Buttons;

/// <summary>What happened to a push-to-talk button.</summary>
public enum ButtonEventKind
{
    Pressed,
    Released,

    /// <summary>The button's device went away, so that the button can't be held.</summary>
    DeviceMissing,

    /// <summary>The button's device came back.</summary>
    DeviceBack,
}
