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
/// <remarks>
/// Runs on the dispatcher only, as do the queue's results; the time-out is posted to it. It ends the LLM's exchange in
/// flight once the player has moved on (docs/voice.md "One Exchange"): at a press, at any utterance, at voice's
/// switch-off and at <see cref="Dispose"/>. The actions an exchange chose are carried out only while it has not ended,
/// and an utterance only in the voice session it was recognised in (GAME-11, GAME-15).
/// </remarks>
/// <param name="post">Runs work on the dispatcher: <c>Dispatcher.Post</c>.</param>
/// <param name="ask">
/// Hands an utterance no fixed phrase matched to the LLM (docs/voice.md "When It Is Called"), with the token that ends
/// its exchange; with none, it is not understood.
/// </param>
/// <param name="ownPhrase">Carries out one of the app's own phrases (docs/voice.md "The App's Own Phrases"); with none, it does nothing.</param>
public sealed class CommandRunner(IGameCommands game, Action<Reply> reply, Action<Action> post, TimeProvider time, AppLog log, Action<Unmatched, CancellationToken>? ask = null, Action<WholePhraseKind>? ownPhrase = null) : IDisposable
{
    /// <summary>How long a destructive command waits for its confirmation, from the end of its question's clip.</summary>
    public static readonly TimeSpan ConfirmationTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long the question's clip may take to be done with, waiting in the speaker's queue and playing, before the
    /// time-out runs out regardless, so that a confirmation is never open without end when the speaker never answers.
    /// </summary>
    public static readonly TimeSpan QuestionWait = TimeSpan.FromSeconds(30);

    /// <summary>The most commands one utterance carries out (GAME-17).</summary>
    public const int MostCommands = 3;

    // The destructive command waiting for its confirmation, its time-out, a count that tells a stale time-out from
    // the current one, and the timestamp of its question.
    private FixedPhrase? _waiting;
    private ITimer? _timeout;
    private int _asked;
    private long _askedAt;

    // The LLM's exchange in flight, cancelled once the player moves on; null when none is.
    private CancellationTokenSource? _exchange;

    // The last exchange that ended of itself, whose answer may still be queued to the speaker: cancelled once the player
    // moves on, as one in flight is, so that the speaker drops what is left of it; null when none is.
    private CancellationTokenSource? _answering;

    // Whether the last press ended an exchange, so that a "cancel" spoken in it is answered as one.
    private bool _pressEnded;

    // Whether voice is on, and the voice session: raised at each switch on and off, so that an utterance recognised in
    // one session is never carried out in another.
    private bool _on;
    private int _session;

    /// <summary>
    /// The voice session now, read on the recogniser's thread as an utterance is handed on, so that <see cref="Heard"/>
    /// can tell one recognised before a switch-off from one recognised after it.
    /// </summary>
    public int Session => Volatile.Read(ref _session);

    /// <summary>Voice was switched on: utterances of this session are carried out from now on.</summary>
    public void SwitchedOn()
    {
        Interlocked.Increment(ref _session);
        _on = true;
    }

    /// <summary>
    /// Voice is being switched off: the exchange in flight ends, a command waiting is dropped, and nothing recognised in
    /// the session that ends is carried out. Called before the recogniser is stopped, so that a clip it finishes during
    /// the switch-off carries this session's number.
    /// </summary>
    public void SwitchedOff()
    {
        Interlocked.Increment(ref _session);
        _on = false;
        EndExchange();
        if (_waiting is { } command)
        {
            Clear();
            log.Info($"The confirmation of {command.Name} was dropped, since voice was switched off");
        }
    }

    /// <summary>
    /// A push-to-talk button was pressed: the player is moving on, so the exchange in flight ends.
    /// <paramref name="answerCut"/> says that the press cut an answer still to be spoken (<c>Speaker.Hold</c>), so that
    /// the press counts as ending its exchange even when that exchange had ended of itself.
    /// </summary>
    public void Pressed(bool answerCut = false) => _pressEnded = EndExchange() | answerCut;

    /// <summary>
    /// The actions an exchange chose, on the dispatcher: carried out as a matched utterance's commands are, unless the
    /// exchange ended before they arrived, as it does once the player has moved on.
    /// </summary>
    public void Chosen(IReadOnlyList<FixedPhrase> commands, CancellationToken exchange)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (exchange.IsCancellationRequested || !_on)
        {
            log.Info("The actions the LLM chose were dropped, since the player had moved on");
            return;
        }

        Drop();
        Carry(commands);
    }

    /// <summary>
    /// The exchange given ended of itself, answered or not, so that "cancel" no longer counts it as in flight. Its token
    /// is kept until the player moves on, and then cancelled, so that its answer still queued is not spoken.
    /// </summary>
    public void ExchangeDone(CancellationToken exchange)
    {
        if (_exchange is { } current && current.Token == exchange)
        {
            _exchange = null;
            _answering?.Dispose();
            _answering = current;
        }
    }

    /// <summary>
    /// Handles one utterance, on the dispatcher, recognised in voice session <paramref name="session"/>
    /// (<see cref="Session"/>); one from a session that has ended, or heard while voice is off, is dropped.
    /// </summary>
    public void Heard(Utterance utterance, int session)
    {
        if (!_on || session != _session)
        {
            log.Info("An utterance recognised as voice switched off was dropped");
            return;
        }

        // Any utterance ends the exchange in flight, as its press did, so that nothing an earlier one asked for is sent
        // after it.
        var ended = EndExchange() | _pressEnded;
        _pressEnded = false;
        switch (utterance)
        {
            case NoSpeech:
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Confirm }:
                Confirm();
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Cancel }:
                // "Cancel" with an exchange ended and nothing waiting is answered as a cancel, since it was one.
                if (!Drop())
                {
                    Say(ended ? new Cancelled() : new SayAgain());
                }

                return;
            case HeardWholePhrase whole:
                // The app's own phrases drop a command waiting, as any utterance does, and send nothing to the game.
                Drop();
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
                Drop();
                if (ask is null)
                {
                    Say(new SayAgain());
                }
                else
                {
                    _exchange = new CancellationTokenSource();
                    ask(unmatched, _exchange.Token);
                }

                return;
            case HeardCommands commands:
                Drop();
                Carry(commands.Phrases);
                return;
        }
    }

    /// <summary>At shutdown: the exchange in flight ends, and nothing waits any longer.</summary>
    public void Dispose()
    {
        _on = false;
        EndExchange();
        Clear();
    }

    /// <summary>
    /// Ends the exchange in flight, if one is, and silences what the last one to end of itself left queued; false when
    /// none was in flight.
    /// </summary>
    private bool EndExchange()
    {
        if (_answering is { } answering)
        {
            // Cancelled, then disposed: the token stays cancelled for the sayings that carry it.
            _answering = null;
            answering.Cancel();
            answering.Dispose();
        }

        if (_exchange is not { } exchange)
        {
            return false;
        }

        // Cancelled but not disposed, since the exchange may still be registering with its token; it holds no timer.
        _exchange = null;
        exchange.Cancel();
        log.Info("The exchange in flight was ended, since the player moved on");
        return true;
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
            Say(new NoGame());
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
                Say(new OnlyFirstThree());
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
                Say(failed is { } reason ? ReplyFor(reason) : new Sent());
                if (tooMany)
                {
                    Say(new OnlyFirstThree());
                }
            });
        }
    }

    /// <summary>
    /// Asks for the confirmation of a destructive command, replacing one already waiting. Its time-out is set once the
    /// question's clip is done with (<see cref="QuestionEnded"/>); until then only <see cref="QuestionWait"/> bounds it.
    /// </summary>
    private void Ask(FixedPhrase command)
    {
        _waiting = command;
        var asked = ++_asked;
        _askedAt = time.GetTimestamp();
        TimeOutIn(asked, QuestionWait + ConfirmationTimeout);
        log.Info($"A confirmation of {command.Name} was asked");
        Say(new Question(command, began => post(() => QuestionEnded(asked, began))));
    }

    /// <summary>
    /// The question's clip is done with: the time-out runs from now when its own clip played, so that a clip that
    /// waited in the queue doesn't shorten the player's time, and from the question when a system sound stood in, the
    /// clip was dropped, or the speaker was off.
    /// </summary>
    private void QuestionEnded(int asked, bool began)
    {
        if (asked != _asked || _waiting is null)
        {
            return;
        }

        var left = began ? ConfirmationTimeout : ConfirmationTimeout - time.GetElapsedTime(_askedAt);
        TimeOutIn(asked, left > TimeSpan.Zero ? left : TimeSpan.Zero);
    }

    private void TimeOutIn(int asked, TimeSpan due)
    {
        _timeout?.Dispose();
        _timeout = time.CreateTimer(_ => post(() => TimedOut(asked)), null, due, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Sends the command waiting, as any other is sent; with nothing waiting, "confirm" is no command.</summary>
    private void Confirm()
    {
        if (_waiting is not { } command)
        {
            log.Info("A confirmation came with nothing waiting");
            Say(new SayAgain());
            return;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was given");
        if (!game.GameRunning)
        {
            log.Info("No command was carried out, since the game isn't running");
            Say(new NoGame());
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
        Say(new Cancelled());
    }

    /// <summary>Drops the command waiting, if one is, and says so; false when none was.</summary>
    private bool Drop()
    {
        if (_waiting is not { } command)
        {
            return false;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was cancelled");
        Say(new Cancelled());
        return true;
    }

    private void Clear()
    {
        _waiting = null;
        _timeout?.Dispose();
        _timeout = null;
    }

    private void Say(Reply what) => reply(what);

    private static Reply ReplyFor(SendOutcome outcome) => outcome switch
    {
        SendOutcome.NoFocus => new NoFocus(),
        SendOutcome.NotBound => new NotBound(),
        _ => new GameRefused(),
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
