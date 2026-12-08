using Mags.App.Actions;
using Mags.ConsoleCommands;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Buttons;

namespace Mags.App;

/// <summary>
/// The voice chat's mute key set up from the Voice Chat page (ADR 0047, docs/voice-listening.md "Muting the Chat"): the
/// keys it may be with what makes each unusable, the key kept, and the key sent once or held for the chat, as actions
/// cancelled when the window goes. The rules, the send and the hold are <c>voice mute-key</c>'s, through the same code
/// (<see cref="Option"/>, <see cref="SendAsync"/>, <see cref="HoldAsync"/>). Every member but those is called on the
/// dispatcher.
/// </summary>
/// <param name="mute">
/// The mute key push-to-talk holds, which the send and the test hold too, so that neither lets up a key a private press
/// still holds.
/// </param>
/// <param name="wait">Waits a time, as the send's delay and the test's hold; a test passes one it controls.</param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class MuteKeySetup(
    SettingsStore store,
    Func<ActionBindings> bindings,
    IChatMute mute,
    ActionRunner runner,
    Func<TimeSpan, CancellationToken, Task> wait,
    Action<AppMessage> send,
    AppLog log)
{
    // The list last sent, so that one that says nothing new is not sent again.
    private AppMessage.MuteKeys? _sent;

    /// <summary>
    /// <paramref name="key"/> as a mute key, with what makes it unusable, if anything: the rule of
    /// <see cref="ChatMute.Problem"/>, then <see cref="PushToTalkButtons.Holding"/>, the pick's rule the other way round.
    /// </summary>
    public static MuteKeyOption Option(ActionBindings bindings, PushToTalkButtons buttons, string key)
    {
        switch (ChatMute.Problem(bindings, key))
        {
            case KeyNotSendable:
                return new MuteKeyOption(key, MuteKeyRefusal.NotSendable, null, null);
            case KeyBoundInGame bound:
                return new MuteKeyOption(key, MuteKeyRefusal.BoundInGame, MuteKeyCommand.ActionName(bound.Action), null);
        }

        return buttons.Holding(key) is { } mode
            ? new MuteKeyOption(key, MuteKeyRefusal.PushToTalkButton, null, mode == PushToTalkMode.Private ? ButtonMode.Private : ButtonMode.Shared)
            : new MuteKeyOption(key, null, null, null);
    }

    /// <summary>
    /// Waits <see cref="MuteKeyCommand.Wait"/>, then sends the key once, down and up, for the chat to record it. A
    /// cancel during the wait sends nothing.
    /// </summary>
    public static async Task<ActionOutcome> SendAsync(IChatMute mute, Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancellation)
    {
        try
        {
            await wait(MuteKeyCommand.Wait, cancellation);
        }
        catch (OperationCanceledException)
        {
            return ActionOutcome.Cancelled;
        }

        if (mute.Down() != ChatMuteOutcome.Sent)
        {
            return ActionOutcome.SendRefused;
        }

        mute.Up();
        return ActionOutcome.Done;
    }

    /// <summary>
    /// Holds the key down for <see cref="MuteKeyCommand.Wait"/>, so that the player sees the chat mute; <paramref name="held"/>
    /// is called once it is down. A cancel lets it up at once, and it goes up however the hold ends, so that the chat
    /// is never left muted by a key no keyboard has.
    /// </summary>
    public static async Task<ActionOutcome> HoldAsync(IChatMute mute, Func<TimeSpan, CancellationToken, Task> wait, Action held, CancellationToken cancellation)
    {
        if (mute.Down() != ChatMuteOutcome.Sent)
        {
            return ActionOutcome.SendRefused;
        }

        try
        {
            held();
            await wait(MuteKeyCommand.Wait, cancellation);
            return ActionOutcome.Done;
        }
        catch (OperationCanceledException)
        {
            return ActionOutcome.Cancelled;
        }
        finally
        {
            mute.Up();
        }
    }

    /// <summary>A window connected: the list is sent to it next whatever was sent before.</summary>
    public void Connected() => _sent = null;

    /// <summary>Sends the window the mute key and the keys it may be, unless they are what was last sent.</summary>
    public void SendKeys(Settings settings)
    {
        var shown = Keys(settings);
        if (_sent is { } sent && sent.Current == shown.Current && sent.Keys.SequenceEqual(shown.Keys))
        {
            return;
        }

        _sent = shown;
        send(shown);
    }

    /// <summary>
    /// Keeps <paramref name="key"/> as the mute key when it is one of F13 to F24 that nothing makes unusable (LOCAL-13);
    /// the settings written, or null when it was refused or they can't be written. The window is sent the list either
    /// way.
    /// </summary>
    public Settings? Set(string key, Settings settings)
    {
        // Sent whatever was sent before, so that the window's list goes back to the key in use after a refusal.
        _sent = null;
        Settings? changed = null;
        if (!MuteKeyCommand.Keys.Contains(key))
        {
            log.Warning("The mute key picked was not kept, since it is not one of F13 to F24");
        }
        else if (Option(bindings(), settings.Buttons, key).Refusal is { } refusal)
        {
            log.Info($"The mute key picked was not kept, since it is {Said(refusal)}");
        }
        else if ((changed = store.Update(current => current with { MuteKey = key })) is null)
        {
            log.Warning("The mute key was not kept, since the settings can't be written");
        }
        else
        {
            log.Info("The mute key was changed");
        }

        SendKeys(changed ?? settings);
        return changed;
    }

    /// <summary>
    /// Starts the send (<see cref="ActionKind.SendMuteKey"/>) or the hold (<see cref="ActionKind.TestMuteKey"/>) of the
    /// mute key in <paramref name="settings"/>, refused when the key is unusable, with the same rule as the list's.
    /// </summary>
    public void Start(ActionKind kind, Settings settings)
    {
        // The list first, so that a key bound in the game while the window was open shows as it is now.
        SendKeys(settings);
        if (Option(bindings(), settings.Buttons, settings.MuteKey).Refusal is { } refusal)
        {
            log.Info($"The action {kind} was refused, since the mute key is {Said(refusal)}");
            send(new AppMessage.ActionRefused(kind, ActionRefusal.MuteKeyUnusable));
            return;
        }

        runner.Start(new AppAction(
            kind,
            WhenWindowGoes.Cancel,
            (_, token) => kind == ActionKind.SendMuteKey ? SendAsync(mute, wait, token) : HoldAsync(mute, wait, static () => { }, token)));
    }

    private AppMessage.MuteKeys Keys(Settings settings)
    {
        var now = bindings();
        return new AppMessage.MuteKeys(settings.MuteKey, [.. MuteKeyCommand.Keys.Select(key => Option(now, settings.Buttons, key))]);
    }

    private static string Said(MuteKeyRefusal refusal) => refusal switch
    {
        MuteKeyRefusal.NotSendable => "not a key the app can send",
        MuteKeyRefusal.BoundInGame => "bound in the game",
        _ => "a push-to-talk button",
    };
}
