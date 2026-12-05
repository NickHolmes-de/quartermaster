namespace Quartermaster.Voice.Buttons;

/// <summary>The button picked is the other mode's already, so it can't be both.</summary>
public sealed record OtherModesButton(PushToTalkMode Mode);

/// <summary>The button picked is the voice chat's mute key, which a private press holds down.</summary>
public sealed record TheMuteKey;

/// <summary>Why a button can't be a mode's push-to-talk button (docs/voice-listening.md "Picking a Button").</summary>
public union ButtonClash(OtherModesButton, TheMuteKey);
