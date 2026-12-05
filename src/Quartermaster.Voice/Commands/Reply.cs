using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Commands;

/// <summary>Every command of the utterance was sent: the acknowledgement tone.</summary>
public sealed record Sent;

/// <summary>Not understood, or a confirmation with nothing waiting: "Say again."</summary>
public sealed record SayAgain;

/// <summary>A command not sent, since the game lacked the focus: "The game needs the focus."</summary>
public sealed record NoFocus;

/// <summary>A command not sent, since its action has no keyboard binding: "That command has no key."</summary>
public sealed record NotBound;

/// <summary>A command not sent, refused by Windows or the game, or its key can't be sent: "The game refused that."</summary>
public sealed record GameRefused;

/// <summary>No game is running: "The game isn't running."</summary>
public sealed record NoGame;

/// <summary>More than three commands in one utterance: "Only the first three."</summary>
public sealed record OnlyFirstThree;

/// <summary>A destructive command waits for its confirmation: its question, such as "Eject? Say confirm."</summary>
/// <param name="Ended">
/// Told once the question's clip is done with, as <see cref="ClipSaying.Ended"/> is, so that the confirmation's
/// time-out runs from the clip's end; null when nothing waits on it.
/// </param>
public sealed record Question(FixedPhrase Command, Action<bool>? Ended = null);

/// <summary>A confirmation not given in time, or cancelled: "Cancelled."</summary>
public sealed record Cancelled;

/// <summary>
/// What the player hears back for an utterance (docs/voice-callouts.md "What the Player Hears"): a case of its own for
/// each reply, so that a new one is a compile error until it has a clip, and only a question names a command.
/// </summary>
public union Reply(Sent, SayAgain, NoFocus, NotBound, GameRefused, NoGame, OnlyFirstThree, Question, Cancelled)
{
    /// <summary>
    /// The name of the clip it plays (docs/voice-speaking.md "The Clips"), which the log may name: <c>say_again</c>, or
    /// a question's <c>confirm_eject</c>; the tone for a command sent.
    /// </summary>
    public string Clip => this switch
    {
        Sent => ClipTable.ToneName,
        SayAgain => ClipTable.SayAgain,
        NoFocus => ClipTable.NoFocus,
        NotBound => ClipTable.NotBound,
        GameRefused => ClipTable.Refused,
        NoGame => ClipTable.NoGame,
        OnlyFirstThree => ClipTable.OnlyFirstThree,
        Question question => ClipTable.Question(question.Command),
        Cancelled => ClipTable.Cancelled,
    };
}
