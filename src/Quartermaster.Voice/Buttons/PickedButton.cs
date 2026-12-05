namespace Quartermaster.Voice.Buttons;

/// <summary>A button picked, with the name the console shows the player and never logs.</summary>
public sealed record PickedButton(PushToTalkButton Button, string Name);
