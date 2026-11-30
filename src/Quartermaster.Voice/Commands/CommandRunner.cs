using System.Globalization;
using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Voice.Commands;

/// <summary>
/// Carries out what an utterance said (docs/voice.md "Carrying Out a Command", "Destructive Actions"): each command
/// as one press of its action, in the order spoken, at most three of them (GAME-15, GAME-17); a destructive one only
/// once "confirm", spoken alone in a new utterance, has confirmed it within the time-out (GAME-11). Nothing is sent but
/// the commands of an utterance, and nothing is sent again without a new one. What the player hears goes to
/// <c>reply</c>, and the log names each command by its name, never the words.
/// </summary>
/// <remarks>Runs on the dispatcher only, as do the queue's results; the time-out is posted to it.</remarks>
/// <param name="post">Runs work on the dispatcher: <c>Dispatcher.Post</c>.</param>
/// <param name="ask">Hands an utterance no fixed phrase matched to the LLM (docs/voice.md "When It Is Called"); with none, it is not understood.</param>
/// <param name="ownPhrase">Carries out one of the app's own phrases (docs/voice.md "The App's Own Phrases"); with none, it does nothing.</param>
public sealed class CommandRunner(IGameCommands game, Action<Reply> reply, Action<Action> post, TimeProvider time, AppLog log, Action<Unmatched>? ask = null, Action<WholePhraseKind>? ownPhrase = null) : IDisposable
{
    /// <summary>How long a destructive command waits for its confirmation.</summary>
    public static readonly TimeSpan ConfirmationTimeout = TimeSpan.FromSeconds(10);

    /// <summary>The most commands one utterance carries out (GAME-17).</summary>
    public const int MostCommands = 3;

    // The destructive command waiting for its confirmation, its time-out, and a count that tells a stale time-out from
    // the current one.
    private FixedPhrase? _waiting;
    private ITimer? _timeout;
    private int _asked;

    /// <summary>Handles one utterance, on the dispatcher.</summary>
    public void Heard(Utterance utterance)
    {
        switch (utterance)
        {
            case NoSpeech:
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Confirm }:
                Confirm();
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Cancel }:
                if (!Drop("cancelled"))
                {
                    Say(new Reply(ReplyKind.SayAgain));
                }

                return;
            case HeardWholePhrase whole:
                // The app's own phrases drop a command waiting, as any utterance does, and send nothing to the game.
                Drop("cancelled");
                if (ownPhrase is null)
                {
                    log.Info($"The phrase {whole.Phrase.Name} does nothing here");
                }
                else
                {
                    log.Info($"The phrase {whole.Phrase.Name} was heard");
                    ownPhrase(whole.Phrase.Kind);
                }

                return;
            case Unmatched unmatched:
                Drop("cancelled");
                if (ask is null)
                {
                    Say(new Reply(ReplyKind.SayAgain));
                }
                else
                {
                    ask(unmatched);
                }

                return;
            case HeardCommands commands:
                Drop("cancelled");
                Carry(commands.Phrases);
                return;
        }
    }

    public void Dispose()
    {
        _timeout?.Dispose();
        _timeout = null;
    }

    /// <summary>
    /// Carries out the first three commands, in order: a destructive one waits for its confirmation, and the rest are
    /// sent. Once every send has answered, the player hears the tone, or the first reason one was not sent.
    /// </summary>
    private void Carry(IReadOnlyList<FixedPhrase> commands)
    {
        if (!game.GameRunning)
        {
            log.Info("No command was carried out, since the game isn't running");
            Say(new Reply(ReplyKind.NoGame));
            return;
        }

        var carried = commands.Take(MostCommands).ToList();
        var tooMany = commands.Count > MostCommands;
        if (tooMany)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"Only the first {MostCommands} of {commands.Count} commands are carried out"));
        }

        var sent = carried.Where(c => !c.Destructive).ToList();
        foreach (var destructive in carried.Where(c => c.Destructive))
        {
            Ask(destructive);
        }

        Send(sent, tooMany);
    }

    /// <summary>Sends the commands, each its own (GAME-15), and replies once all have answered.</summary>
    private void Send(List<FixedPhrase> commands, bool tooMany)
    {
        if (commands.Count == 0)
        {
            if (tooMany)
            {
                Say(new Reply(ReplyKind.OnlyFirstThree));
            }

            return;
        }

        var outcomes = new SendOutcome?[commands.Count];
        var answered = 0;
        for (var i = 0; i < commands.Count; i++)
        {
            var index = i;
            var command = commands[i];
            game.Send(command, outcome =>
            {
                outcomes[index] = outcome;
                log.Info(outcome == SendOutcome.Sent
                    ? $"The command {command.Name} was sent"
                    : $"The command {command.Name} was not sent: {Describe(outcome)}");
                if (++answered < commands.Count)
                {
                    return;
                }

                // The first reason in the order spoken, so that the player hears why the earliest one failed.
                var failed = outcomes.FirstOrDefault(o => o != SendOutcome.Sent);
                Say(new Reply(failed is { } reason ? ReplyFor(reason) : ReplyKind.Sent));
                if (tooMany)
                {
                    Say(new Reply(ReplyKind.OnlyFirstThree));
                }
            });
        }
    }

    /// <summary>Asks for the confirmation of a destructive command, replacing one already waiting.</summary>
    private void Ask(FixedPhrase command)
    {
        _timeout?.Dispose();
        _waiting = command;
        var asked = ++_asked;
        _timeout = time.CreateTimer(_ => post(() => TimedOut(asked)), null, ConfirmationTimeout, Timeout.InfiniteTimeSpan);
        log.Info($"A confirmation of {command.Name} was asked");
        Say(new Reply(ReplyKind.Question, command));
    }

    /// <summary>Sends the command waiting, as any other is sent; with nothing waiting, "confirm" is no command.</summary>
    private void Confirm()
    {
        if (_waiting is not { } command)
        {
            log.Info("A confirmation came with nothing waiting");
            Say(new Reply(ReplyKind.SayAgain));
            return;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was given");
        if (!game.GameRunning)
        {
            log.Info("No command was carried out, since the game isn't running");
            Say(new Reply(ReplyKind.NoGame));
            return;
        }

        Send([command], tooMany: false);
    }

    private void TimedOut(int asked)
    {
        if (asked != _asked || _waiting is not { } command)
        {
            return;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} timed out");
        Say(new Reply(ReplyKind.Cancelled));
    }

    /// <summary>Drops the command waiting, if one is, and says so; false when none was.</summary>
    private bool Drop(string how)
    {
        if (_waiting is not { } command)
        {
            return false;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was {how}");
        Say(new Reply(ReplyKind.Cancelled));
        return true;
    }

    private void Clear()
    {
        _waiting = null;
        _timeout?.Dispose();
        _timeout = null;
    }

    private void Say(Reply what) => reply(what);

    private static ReplyKind ReplyFor(SendOutcome outcome) => outcome switch
    {
        SendOutcome.NoFocus => ReplyKind.NoFocus,
        SendOutcome.NotBound => ReplyKind.NotBound,
        _ => ReplyKind.Refused,
    };

    private static string Describe(SendOutcome outcome) => outcome switch
    {
        SendOutcome.NoFocus => "the game lacked the focus",
        SendOutcome.NotBound => "its action has no keyboard binding",
        SendOutcome.NoScanCode => "its key can't be sent",
        SendOutcome.NotInTable => "its action is not in the table",
        _ => "refused",
    };
}
