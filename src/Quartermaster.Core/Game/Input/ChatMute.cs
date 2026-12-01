using Quartermaster.Game.Bindings;

namespace Quartermaster.Game.Input;

/// <summary>How a press of the chat's mute key went.</summary>
public enum ChatMuteOutcome
{
    Sent,

    /// <summary>The key is bound to an action in the game, so it was not sent.</summary>
    BoundInGame,

    /// <summary>The key is not one the app can send, or Windows refused it.</summary>
    Refused,
}

/// <summary>The mute key's name names no key the app can send.</summary>
public sealed record KeyNotSendable;

/// <summary>The mute key is bound in the game to <paramref name="Action"/>, so it is never sent, since holding it would act in the game.</summary>
public sealed record KeyBoundInGame(BoundAction Action);

/// <summary>Why a key can't be the chat's mute key (docs/voice.md "Muting the Chat").</summary>
public union MuteKeyProblem(KeyNotSendable, KeyBoundInGame);

/// <summary>
/// Holds down the voice chat's push-to-mute key, sent as a scan code, while a private push-to-talk press is held
/// (docs/voice.md "Muting the Chat"). The key goes to whatever window has the focus, the game's during play, so it is
/// checked against the player's bindings at each press, and one bound to any action is not sent. Nothing touches the
/// chat's process.
/// </summary>
/// <param name="key">The game's name of the mute key, as the settings keep it: <c>f13</c>.</param>
/// <param name="bindings">The player's bindings now, as <see cref="BindingStore.Current"/> gives them.</param>
public sealed class ChatMute(IGameKeyboard keyboard, Func<ActionBindings> bindings, string key)
{
    private readonly Lock _gate = new();
    private ScanCode? _down;

    /// <summary>
    /// The one rule for a mute key, which each press and <c>voice mute-key</c> check: null when <paramref name="key"/>
    /// can be sent and nothing in the game is bound to it, else why not.
    /// </summary>
    public static MuteKeyProblem? Problem(ActionBindings bindings, string key)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if (GameKeys.Of(key) is not { } code)
        {
            return new KeyNotSendable();
        }

        if (GameKeys.BoundTo(bindings, code.Code, code.IsExtended) is { } bound)
        {
            return new KeyBoundInGame(bound);
        }

        return null;
    }

    /// <summary>Puts the key down, unless it is bound in the game or can't be sent (<see cref="Problem"/>).</summary>
    public ChatMuteOutcome Down()
    {
        ArgumentNullException.ThrowIfNull(keyboard);
        lock (_gate)
        {
            switch (Problem(bindings(), key))
            {
                case KeyNotSendable:
                    return ChatMuteOutcome.Refused;
                case KeyBoundInGame:
                    return ChatMuteOutcome.BoundInGame;
            }

            var code = GameKeys.Of(key)!.Value;
            if (!keyboard.Send([InputStep.KeyDown(code)]))
            {
                return ChatMuteOutcome.Refused;
            }

            _down = code;
            return ChatMuteOutcome.Sent;
        }
    }

    /// <summary>Lets the key up; nothing when it is not down.</summary>
    public void Up()
    {
        lock (_gate)
        {
            if (_down is { } code)
            {
                keyboard.Send([InputStep.KeyUp(code)]);
                _down = null;
            }
        }
    }
}
