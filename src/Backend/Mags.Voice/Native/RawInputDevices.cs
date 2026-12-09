namespace Mags.Voice.Native;

/// <summary>The devices a listener of the <see cref="RawInputReader"/> reads (docs/voice-listening.md "Reading the Button").</summary>
[Flags]
public enum RawInputDevices
{
    None = 0,

    /// <summary>The keyboard: usage page 1, usage 6.</summary>
    Keyboard = 1,

    /// <summary>Joysticks and gamepads: usage page 1, usages 4 and 5.</summary>
    Controllers = 2,
}
