namespace Quartermaster.Voice.Buttons;

/// <summary>A push-to-talk button pressed or released, or its device gone or back.</summary>
public readonly record struct ButtonEvent(PushToTalkMode Mode, ButtonEventKind Kind);
