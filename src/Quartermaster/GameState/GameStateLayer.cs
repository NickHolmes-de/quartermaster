using System.Diagnostics;
using Quartermaster.Logging;

namespace Quartermaster.GameState;

/// <summary>
/// The named signals the app reads, fed by sources of different trust. It is called only on the dispatcher, so that it
/// needs no lock; a debug build checks that no two threads are in it at once. A change made while subscribers are
/// being told, as by a subscriber that publishes, waits until they have all been told, so that each sees a signal's
/// values in the order they were shown.
/// </summary>
internal sealed class GameStateLayer
{
    // Ordered, since Signals and Readings promise the order given.
    private readonly OrderedDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly OrderedDictionary<string, ReadingEntry> _readings = new(StringComparer.Ordinal);
    private readonly AppLog _log;

    /// <summary>The changes made while subscribers are being told, run in order once the round ends.</summary>
    private readonly Queue<Action> _waiting = new();

    /// <summary>Whether a round runs now: a change, or a first callback, and what they tell subscribers.</summary>
    private bool _inRound;

    /// <summary>The managed id of the thread running a round, or 0; read only by the debug check.</summary>
    private int _roundThread;

    /// <param name="readings">The numbers beside the signals; none when omitted.</param>
    public GameStateLayer(IEnumerable<Signal> signals, AppLog log, IEnumerable<Reading>? readings = null)
    {
        foreach (var signal in signals)
        {
            _entries.Add(signal.Id, new Entry(signal));
        }

        foreach (var reading in readings ?? [])
        {
            _readings.Add(reading.Id, new ReadingEntry(reading));
        }

        _log = log;
    }

    /// <summary>
    /// Raised after a subscription is made or disposed, so that a part can run only while a subscriber that needs
    /// it is visible.
    /// </summary>
    public event Action? SubscriptionsChanged;

    /// <summary>The signals, in the order given.</summary>
    public IEnumerable<Signal> Signals => _entries.Values.Select(entry => entry.Signal);

    public Signal Signal(string id) => Find(id).Signal;

    /// <summary>The readings, in the order given.</summary>
    public IEnumerable<Reading> Readings => _readings.Values.Select(entry => entry.Reading);

    public Reading Reading(string id) => FindReading(id).Reading;

    /// <summary>The reading's value, or null when it is unknown.</summary>
    public ReadingValue? Read(string id) => FindReading(id).Value;

    /// <summary>
    /// Calls <paramref name="changed"/> at once with the reading's value, then at each change of its number or
    /// of its being unknown, until the subscription is disposed. A change of the time alone does not call it. A
    /// first call that throws leaves no subscription, and the exception reaches the caller.
    /// </summary>
    public IDisposable SubscribeReading(string id, Action<ReadingValue?> changed)
    {
        var entry = FindReading(id);
        var subscription = new ReadingSubscription(this, entry, changed);
        entry.Subscriptions.Add(subscription);
        First(() => changed(entry.Value), () => entry.Subscriptions.Remove(subscription));
        SubscriptionsChanged?.Invoke();
        return subscription;
    }

    /// <summary>
    /// Sets a reading to <paramref name="number"/>, taken at <paramref name="time"/>, or to unknown when it is
    /// null. Only telemetry sets one. The caller publishes only a change a subscriber can tell apart, so that the layer only tells its subscribers of a change of the number.
    /// </summary>
    public void PublishReading(string id, double? number, DateTimeOffset time)
    {
        var entry = FindReading(id);
        Change(() =>
        {
            var before = entry.Value;
            entry.Value = number is { } known ? new ReadingValue(known, time) : null;
            if (before?.Number == entry.Value?.Number)
            {
                return;
            }

            foreach (var subscription in entry.Subscriptions.ToArray())
            {
                try
                {
                    subscription.Changed(entry.Value);
                }
                catch (Exception e)
                {
                    _log.Error($"A subscriber to the reading {id} failed", e);
                }
            }
        });
    }

    /// <summary>Whether anything subscribes to the reading now.</summary>
    public bool IsReadingSubscribed(string id) => FindReading(id).Subscriptions.Count > 0;

    /// <summary>
    /// The value shown, or null when it is unknown.
    /// </summary>
    public SignalValue? Value(string id) => Find(id).Shown;

    /// <summary>
    /// Whether a source that reports every change of the signal has claimed it.
    /// </summary>
    public bool IsClaimed(string id) => Find(id).Claims.Count > 0;

    /// <summary>
    /// Calls <paramref name="changed"/> at once with the value shown, then at each change of it, until the
    /// subscription is disposed. A first call that throws leaves no subscription, and the exception reaches the
    /// caller.
    /// </summary>
    public IDisposable Subscribe(string id, Action<SignalValue?> changed)
    {
        var entry = Find(id);
        var subscription = new Subscription(this, entry, changed);
        entry.Subscriptions.Add(subscription);
        First(() => changed(entry.Shown), () => entry.Subscriptions.Remove(subscription));
        SubscriptionsChanged?.Invoke();
        return subscription;
    }

    /// <summary>
    /// Records a source's value. It is shown if it is the newest, unless another source claims the signal.
    /// </summary>
    public void Publish(string id, string state, SignalSource source, DateTimeOffset time)
    {
        var entry = Find(id);
        if (!entry.Signal.States.Contains(state))
        {
            throw new ArgumentException($"{state} is not a state of {id}.", nameof(state));
        }

        Change(() =>
        {
            entry.Values[source] = new SignalValue(state, source, time);
            Update(entry);
        });
    }

    /// <summary>
    /// Says that <paramref name="source"/> reports every change of the signal from now on, so that its
    /// value is the one shown and the game's start and stop leave the signal to it.
    /// </summary>
    public void Claim(string id, SignalSource source)
    {
        var entry = Find(id);
        Change(() =>
        {
            entry.Claims.Add(source);
            Update(entry);
        });
    }

    /// <summary>
    /// Says that <paramref name="source"/> no longer reports every change, and forgets its value, so that
    /// the newest value of the other sources is shown again.
    /// </summary>
    public void Release(string id, SignalSource source)
    {
        var entry = Find(id);
        Change(() =>
        {
            entry.Claims.Remove(source);
            entry.Values.Remove(source);
            Update(entry);
        });
    }

    /// <summary>
    /// Forgets <paramref name="source"/>'s value of the signal, so that the newest value of the other sources is
    /// shown, or unknown when there is none. A claimant's value is shown still unless the source forgotten is the
    /// claimant.
    /// </summary>
    public void Forget(string id, SignalSource source)
    {
        var entry = Find(id);
        Change(() =>
        {
            entry.Values.Remove(source);
            Update(entry);
        });
    }

    /// <summary>
    /// Sets each of the signals to its start state, as assumed state, or to unknown when it has none, as for a ship
    /// just called. A signal a source claims is left to it, and one whose shown value is newer than
    /// <paramref name="asOf"/> is left as it is, so that a press made after the event stays shown.
    /// </summary>
    public void ResetToStart(IEnumerable<string> ids, DateTimeOffset asOf) => Reset(ids, asOf, toStartState: true);

    /// <summary>
    /// Sets each of the signals to unknown, as after a respawn, with the same exceptions as
    /// <see cref="ResetToStart"/>.
    /// </summary>
    public void ResetToUnknown(IEnumerable<string> ids, DateTimeOffset asOf) => Reset(ids, asOf, toStartState: false);

    /// <summary>Whether anything subscribes to the signal now.</summary>
    public bool IsSubscribed(string id) => Find(id).Subscriptions.Count > 0;

    /// <summary>
    /// Sets every signal no source claims to its start state, as assumed state, or to unknown when it has none.
    /// </summary>
    public void GameStarted(DateTimeOffset time)
    {
        CheckThread();
        Change(() =>
        {
            foreach (var entry in _entries.Values.Where(entry => entry.Claims.Count == 0))
            {
                entry.Values.Clear();
                if (entry.Signal.StartState is { } start)
                {
                    entry.Values[SignalSource.Assumed] = new SignalValue(start, SignalSource.Assumed, time);
                }

                Update(entry);
            }
        });
    }

    /// <summary>
    /// Sets every signal no source claims to unknown. A claimed signal keeps only its claimants' values, so that
    /// it turns unknown, and not to a value from before the stop, when its claimant releases it.
    /// </summary>
    public void GameStopped()
    {
        CheckThread();
        Change(() =>
        {
            foreach (var entry in _entries.Values)
            {
                foreach (var source in entry.Values.Keys.Where(source => !entry.Claims.Contains(source)).ToArray())
                {
                    entry.Values.Remove(source);
                }

                Update(entry);
            }
        });
    }

    /// <summary>
    /// The value to show: the most trusted claimant's, or else the newest, the more trusted source winning
    /// a tie.
    /// </summary>
    private static SignalValue? Choose(Entry entry)
    {
        if (entry.Claims.Count > 0)
        {
            return entry.Values.GetValueOrDefault(entry.Claims.Max());
        }

        return entry.Values.Values
            .OrderByDescending(value => value.Time)
            .ThenByDescending(value => value.Source)
            .FirstOrDefault();
    }

    private ReadingEntry FindReading(string id)
    {
        CheckThread();
        return _readings.TryGetValue(id, out var entry)
            ? entry
            : throw new ArgumentException($"{id} is not a reading.", nameof(id));
    }

    private Entry Find(string id)
    {
        CheckThread();
        return _entries.TryGetValue(id, out var entry)
            ? entry
            : throw new ArgumentException($"{id} is not a signal.", nameof(id));
    }

    /// <summary>
    /// The rule of <see cref="ResetToStart"/> and <see cref="ResetToUnknown"/>, kept here so that no source
    /// compares a shown value's time with its own.
    /// </summary>
    private void Reset(IEnumerable<string> ids, DateTimeOffset asOf, bool toStartState)
    {
        var entries = ids.Select(Find).ToArray();
        Change(() =>
        {
            foreach (var entry in entries)
            {
                if (entry.Claims.Count > 0 || entry.Shown is { } shown && shown.Time > asOf)
                {
                    continue;
                }

                if (toStartState && entry.Signal.StartState is { } start)
                {
                    entry.Values[SignalSource.Assumed] = new SignalValue(start, SignalSource.Assumed, asOf);
                }
                else
                {
                    entry.Values.Clear();
                }

                Update(entry);
            }
        });
    }

    /// <summary>
    /// Runs a change now, as a round of its own, or, during a round, once that round ends, so that every subscriber
    /// is told of one value before any is told of the next.
    /// </summary>
    private void Change(Action change)
    {
        if (_inRound)
        {
            _waiting.Enqueue(change);
            return;
        }

        Round(change);
    }

    /// <summary>
    /// A subscription's first call. If it throws, <paramref name="undo"/> removes the subscription before the
    /// exception goes on, so that none is left that the caller can't dispose. During a round it runs at once, since
    /// it changes nothing.
    /// </summary>
    private void First(Action call, Action undo)
    {
        void Guarded()
        {
            try
            {
                call();
            }
            catch
            {
                undo();
                throw;
            }
        }

        if (_inRound)
        {
            Guarded();
        }
        else
        {
            Round(Guarded);
        }
    }

    /// <summary>
    /// Runs <paramref name="first"/>, then each change it caused to wait, in order. A waiting change that throws is
    /// logged, and the rest still run, since its caller has gone on.
    /// </summary>
    private void Round(Action first)
    {
        EnterRound();
        _inRound = true;
        try
        {
            first();
        }
        finally
        {
            try
            {
                while (_waiting.TryDequeue(out var next))
                {
                    try
                    {
                        next();
                    }
                    catch (Exception e)
                    {
                        _log.Error("A change of the game-state layer made by a subscriber failed", e);
                    }
                }
            }
            finally
            {
                _inRound = false;
                LeaveRound();
            }
        }
    }

    /// <summary>
    /// The dispatcher-only rule, in a debug build: a call made while another thread runs a round fails, so that a call
    /// from the wrong thread fails in tests rather than racing in play. The dispatcher's items may run on different
    /// threads one after another, so that only calls at the same time are caught.
    /// </summary>
    [Conditional("DEBUG")]
    private void CheckThread()
    {
        var running = Volatile.Read(ref _roundThread);
        if (running != 0 && running != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException("The game-state layer was called from a second thread while another was in it; it is called only on the dispatcher.");
        }
    }

    [Conditional("DEBUG")]
    private void EnterRound()
    {
        var running = Interlocked.CompareExchange(ref _roundThread, Environment.CurrentManagedThreadId, 0);
        if (running != 0 && running != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException("The game-state layer was called from a second thread while another was in it; it is called only on the dispatcher.");
        }
    }

    [Conditional("DEBUG")]
    private void LeaveRound() => Volatile.Write(ref _roundThread, 0);

    /// <summary>
    /// Chooses the value shown again, and tells each subscriber if it differs from what they were last told. A
    /// subscriber that throws is logged, and the others are still told.
    /// </summary>
    private void Update(Entry entry)
    {
        var shown = Choose(entry);
        var changed = !SignalValue.ShowsAlike(shown, entry.Shown);
        entry.Shown = shown;
        if (!changed)
        {
            return;
        }

        foreach (var subscription in entry.Subscriptions.ToArray())
        {
            try
            {
                subscription.Changed(shown);
            }
            catch (Exception e)
            {
                _log.Error($"A subscriber to {entry.Signal.Id} failed", e);
            }
        }
    }

    private sealed class Entry(Signal signal)
    {
        public Signal Signal { get; } = signal;

        /// <summary>The newest value of each source.</summary>
        public Dictionary<SignalSource, SignalValue> Values { get; } = [];

        public HashSet<SignalSource> Claims { get; } = [];

        public List<Subscription> Subscriptions { get; } = [];

        public SignalValue? Shown { get; set; }
    }

    private sealed class ReadingEntry(Reading reading)
    {
        public Reading Reading { get; } = reading;

        public ReadingValue? Value { get; set; }

        public List<ReadingSubscription> Subscriptions { get; } = [];
    }

    private sealed class ReadingSubscription(GameStateLayer layer, ReadingEntry entry, Action<ReadingValue?> changed) : IDisposable
    {
        public Action<ReadingValue?> Changed { get; } = changed;

        public void Dispose()
        {
            layer.CheckThread();
            if (entry.Subscriptions.Remove(this))
            {
                layer.SubscriptionsChanged?.Invoke();
            }
        }
    }

    private sealed class Subscription(GameStateLayer layer, Entry entry, Action<SignalValue?> changed) : IDisposable
    {
        public Action<SignalValue?> Changed { get; } = changed;

        public void Dispose()
        {
            layer.CheckThread();
            if (entry.Subscriptions.Remove(this))
            {
                layer.SubscriptionsChanged?.Invoke();
            }
        }
    }
}
