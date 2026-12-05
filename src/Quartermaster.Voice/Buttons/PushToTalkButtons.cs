namespace Quartermaster.Voice.Buttons;

/// <summary>
/// The buttons picked for the two modes; either may be null, for a mode left unpicked. It holds the rules between the
/// buttons and the chat's mute key, both ways round, so that the pick and <c>voice mute-key</c> agree: a button can't
/// be the other mode's or the mute key, and a mute key can't be a picked button.
/// </summary>
public sealed record PushToTalkButtons(PushToTalkButton? Private, PushToTalkButton? Shared)
{
    /// <summary>
    /// Why <paramref name="picked"/> can't be <paramref name="mode"/>'s button: it is the other mode's, or the mute key
    /// <paramref name="muteKey"/>; null when it can.
    /// </summary>
    public ButtonClash? Clash(PushToTalkMode mode, PushToTalkButton picked, string muteKey)
    {
        var other = mode == PushToTalkMode.Private ? PushToTalkMode.Shared : PushToTalkMode.Private;
        if ((other == PushToTalkMode.Private ? Private : Shared) is { } otherButton && otherButton.SameButtonAs(picked))
        {
            return new OtherModesButton(other);
        }

        if (picked.IsKey(muteKey))
        {
            return new TheMuteKey();
        }

        return null;
    }

    /// <summary>
    /// The mode whose button is the key <paramref name="key"/>, so that a new mute key is never a picked push-to-talk
    /// button; null when neither is.
    /// </summary>
    public PushToTalkMode? Holding(string key) => Picked().Where(p => p.Button.IsKey(key)).Select(p => (PushToTalkMode?)p.Mode).FirstOrDefault();

    /// <summary>The modes that have a button, with it.</summary>
    public IEnumerable<(PushToTalkMode Mode, PushToTalkButton Button)> Picked()
    {
        if (Private is { } privateButton)
        {
            yield return (PushToTalkMode.Private, privateButton);
        }

        if (Shared is { } sharedButton)
        {
            yield return (PushToTalkMode.Shared, sharedButton);
        }
    }
}
