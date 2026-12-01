using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Voice.Commands;

/// <summary>What the player hears back for an utterance (docs/voice.md "What the Player Hears").</summary>
public enum ReplyKind
{
    /// <summary>Every command of the utterance was sent: the acknowledgement tone.</summary>
    Sent,

    /// <summary>Not understood, or a confirmation with nothing waiting: "Say again."</summary>
    SayAgain,

    /// <summary>A command not sent, since the game lacked the focus: "The game needs the focus."</summary>
    NoFocus,

    /// <summary>A command not sent, since its action has no keyboard binding: "That command has no key."</summary>
    NotBound,

    /// <summary>A command not sent, refused by Windows or the game, or its key can't be sent: "The game refused that."</summary>
    Refused,

    /// <summary>No game is running: "The game isn't running."</summary>
    NoGame,

    /// <summary>More than three commands in one utterance: "Only the first three."</summary>
    OnlyFirstThree,

    /// <summary>A destructive command waits for its confirmation: its question, such as "Eject? Say confirm."</summary>
    Question,

    /// <summary>A confirmation not given in time, or cancelled: "Cancelled."</summary>
    Cancelled,
}

/// <summary>One reply, with the command its question asks about.</summary>
public sealed record Reply(ReplyKind Kind, FixedPhrase? Command = null)
{
    /// <summary>
    /// The name of the clip it plays (docs/voice.md "The Clips"), which the log may name: <c>say_again</c>, or a
    /// question's <c>confirm_eject</c>.
    /// </summary>
    public string Clip => Kind switch
    {
        ReplyKind.Sent => ClipTable.ToneName,
        ReplyKind.SayAgain => ClipTable.SayAgain,
        ReplyKind.NoFocus => ClipTable.NoFocus,
        ReplyKind.NotBound => ClipTable.NotBound,
        ReplyKind.Refused => ClipTable.Refused,
        ReplyKind.NoGame => ClipTable.NoGame,
        ReplyKind.OnlyFirstThree => ClipTable.OnlyFirstThree,
        ReplyKind.Question => ClipTable.Question(Command ?? throw new InvalidOperationException("A question names its command.")),
        ReplyKind.Cancelled => ClipTable.Cancelled,
        _ => Kind.ToString(),
    };
}
