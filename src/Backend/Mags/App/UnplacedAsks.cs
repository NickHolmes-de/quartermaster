using Mags.Labelling;
using Mags.Ledger;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// Answers the report window's unplaced entries' page (docs/report-window.md "Labelling the Unplaced Entries"):
/// lists the entries the rules can't place on <see cref="UiMessage.ListUnplaced"/>, and on
/// <see cref="UiMessage.SetLabel"/> checks the answer against the last list sent (LOCAL-16), appends the label to the
/// ledger as a later record (DATA-10), as <c>mags label</c> does, and sends the list again. The work runs off the
/// dispatcher, one piece at a time, in the order asked. It needs no overlay. The shutdown stops it (<see cref="Stop"/>).
/// </summary>
internal sealed class UnplacedAsks : IDisposable
{
    private readonly Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> _load;
    private readonly string _ledgerPath;
    private readonly TimeZoneInfo _local;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Action<AppMessage> _send;
    private readonly AppLog _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();

    // The last listing sent and what its IDs stand for, and the work's tail; under the gate.
    private int _listing;
    private IReadOnlyDictionary<int, LabelTarget> _targets = new Dictionary<int, LabelTarget>();
    private Task _tail = Task.CompletedTask;

    /// <param name="load">Reads the ledger's records: <see cref="LedgerRecords.FromFile"/>.</param>
    /// <param name="ledgerPath">The ledger's file, which a label is appended to.</param>
    /// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
    /// <param name="send">Sends a message to the UI, on the dispatcher.</param>
    public UnplacedAsks(
        Func<CancellationToken, Task<IReadOnlyList<LedgerRecord>>> load,
        string ledgerPath,
        TimeZoneInfo local,
        TimeProvider time,
        Action<Action> post,
        Action<AppMessage> send,
        AppLog log)
    {
        _load = load;
        _ledgerPath = ledgerPath;
        _local = local;
        _time = time;
        _post = post;
        _send = send;
        _log = log;
    }

    /// <summary>The work handed off the dispatcher, so that a test can wait for it.</summary>
    internal Task Working
    {
        get
        {
            lock (_gate)
            {
                return _tail;
            }
        }
    }

    /// <summary>On the dispatcher: the window asked for the list.</summary>
    public void List() => Then(ListAsync);

    /// <summary>
    /// On the dispatcher: the player answered. An answer to a list since replaced, to an ID the list did not hold, or
    /// with a choice not offered for it is refused and logged by which, with no part of it, and the list is sent again,
    /// so that the window shows what the app holds.
    /// </summary>
    public void Label(int listing, int id, LabelChoice choice)
    {
        LabelTarget? target;
        lock (_gate)
        {
            target = listing == _listing && _targets.TryGetValue(id, out var found) && found.Choices.Contains(choice) ? found : null;

            // An answer taken closes its list, so that a second answer to it, before the list that follows is sent,
            // is refused rather than labelling what the first may have placed.
            if (target is not null)
            {
                _targets = new Dictionary<int, LabelTarget>();
            }
        }

        if (target is null)
        {
            _log.Warning(listing == Listed() ? "A label was refused, since its answer is not one offered for it" : "A label was refused, since its list was replaced");
            List();
            return;
        }

        Then(async cancellation =>
        {
            // A label that could not be written is logged, and the list is sent again all the same, so that the page,
            // which waits for it, can be answered again.
            try
            {
                await LedgerFile.AppendAsync(_ledgerPath, LedgerFile.Line(target.Label(_time.GetUtcNow(), choice)), Task.Delay, cancellation);
                _log.Info("A label was written from the report window");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _log.Error("A label from the report window could not be written", e);
            }

            await ListAsync(cancellation);
        });
    }

    /// <summary>Stops the work, as the shutdown begins: what runs is cancelled, and nothing more is done.</summary>
    public void Stop() => _stop.Cancel();

    public void Dispose() => _stop.Dispose();

    private int Listed()
    {
        lock (_gate)
        {
            return _listing;
        }
    }

    /// <summary>Runs <paramref name="work"/> off the dispatcher after what was asked before it. A failure is logged by its type.</summary>
    private void Then(Func<CancellationToken, Task> work)
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        var token = _stop.Token;
        lock (_gate)
        {
            _tail = _tail.ContinueWith(
                async _ =>
                {
                    try
                    {
                        if (!token.IsCancellationRequested)
                        {
                            await work(token);
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        // The shutdown stopped it.
                    }
                    catch (Exception e)
                    {
                        _log.Error("The unplaced entries could not be listed or labelled", e);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default).Unwrap();
        }
    }

    private async Task ListAsync(CancellationToken cancellation)
    {
        var records = await _load(cancellation);
        int listing;
        lock (_gate)
        {
            listing = _listing + 1;
        }

        var (message, targets) = UnplacedListing.Of(records, _local, listing);
        lock (_gate)
        {
            _listing = listing;
            _targets = targets;
        }

        _post(() => _send(message));
    }
}
