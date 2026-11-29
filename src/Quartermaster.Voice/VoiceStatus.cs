namespace Quartermaster.Voice;

/// <summary>Voice is off, as the player chose.</summary>
public sealed record VoiceOff;

/// <summary>Voice is on and listens for a press.</summary>
public sealed record VoiceOn;

/// <summary>Voice was left off: no push-to-talk button is picked.</summary>
public sealed record NoButtonPicked;

/// <summary>A picked controller button's device is not connected, so that the button can't be held.</summary>
public sealed record ButtonDeviceMissing;

/// <summary>Windows' privacy settings deny the app the microphone.</summary>
public sealed record MicrophoneDenied;

/// <summary>The microphone can't be opened for another reason.</summary>
public sealed record MicrophoneUnavailable;

/// <summary>The voice chat's mute key was refused by Windows or is not one the app can send, so a private press opens no microphone.</summary>
public sealed record MuteKeyRefused;

/// <summary>The voice chat's mute key is bound to an action in the game, so a private press opens no microphone.</summary>
public sealed record MuteKeyBound;

/// <summary>
/// Voice's state, which the tray shows beside the app's (docs/voice.md "The App's States"). Each problem is a case of
/// its own, so that a new one is a compile error until it has a text. The text holds no value.
/// </summary>
public union VoiceStatus(VoiceOff, VoiceOn, NoButtonPicked, ButtonDeviceMissing, MicrophoneDenied, MicrophoneUnavailable, MuteKeyRefused, MuteKeyBound)
{
    /// <summary>Whether voice listens for a press, whatever problem a press last had.</summary>
    public bool IsOn => this is not (VoiceOff or NoButtonPicked);

    /// <summary>The tray's second line.</summary>
    public string Text => this switch
    {
        VoiceOff => "Voice off",
        VoiceOn => "Voice on",
        NoButtonPicked => "Voice: no push-to-talk button is picked",
        ButtonDeviceMissing => "Voice: a push-to-talk button's device is missing",
        MicrophoneDenied => "Voice: microphone access is off in Windows' settings",
        MicrophoneUnavailable => "Voice: the microphone is unavailable",
        MuteKeyRefused => "Voice: the chat's mute key can't be sent",
        MuteKeyBound => "Voice: the chat's mute key is bound in the game",
    };
}
