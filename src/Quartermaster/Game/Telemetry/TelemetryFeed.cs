using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// Decodes the stream's frames off the dispatcher, and posts to it only a frame that changes a signal or
/// that a reading's gate lets through, so that 17 frames a second cost the dispatcher nothing while nothing a
/// subscriber shows changes (docs/telemetry.md "The Feed"). The connection calls it from its own thread; a lock keeps a
/// run that is stopping apart from the next.
/// </summary>
internal sealed class TelemetryFeed
{
    private readonly Action<Action> _post;
    private readonly TelemetrySignalSource _source;
    private readonly TimeProvider _time;
    private readonly ReadingGate _gate;
    private readonly Lock _lock = new();

    private ProtoSchema? _schema;
    private TelemetrySignals? _signals;
    private TelemetryReadings? _readings;
    private Dictionary<string, TelemetryState>? _last;

    /// <param name="post">Runs work on the dispatcher, as <c>Dispatcher.Post</c> does.</param>
    /// <param name="readings">The readings the layer holds, whose steps the gate applies.</param>
    public TelemetryFeed(Action<Action> post, TelemetrySignalSource source, IEnumerable<Reading> readings, TimeProvider time)
    {
        _post = post;
        _source = source;
        _gate = new ReadingGate(readings);
        _time = time;
    }

    /// <summary>Takes one frame, a <c>TelemetryStreamResponse</c> of the build whose schema is given.</summary>
    public void Frame(ProtoSchema schema, byte[] frame)
    {
        var time = _time.GetUtcNow();
        Dictionary<string, TelemetryState> states;
        Dictionary<string, double?> readings;
        bool signalsChanged;
        lock (_lock)
        {
            if (!ReferenceEquals(schema, _schema))
            {
                _schema = schema;
                _signals = new TelemetrySignals(schema);
                _readings = new TelemetryReadings(schema);
                _last = null;
                _gate.Reset();
            }

            states = _signals!.Decode(frame);
            readings = _gate.Filter(_readings!.Decode(frame), time);
            signalsChanged = _last is null || !Same(_last, states);
            if (signalsChanged)
            {
                _last = states;
            }
        }

        if (!signalsChanged && readings.Count == 0)
        {
            return;
        }

        _post(() =>
        {
            if (signalsChanged)
            {
                _source.Apply(states, time);
            }

            if (readings.Count > 0)
            {
                _source.ApplyReadings(readings, time);
            }
        });
    }

    /// <summary>The stream stopped: its signals are released, and its readings turn unknown.</summary>
    public void Ended()
    {
        lock (_lock)
        {
            _last = null;
            _gate.Reset();
        }

        var time = _time.GetUtcNow();
        _post(() => _source.Ended(time));
    }

    /// <summary>Whether two frames give every signal the same state; an unnamed value equals any other.</summary>
    private static bool Same(Dictionary<string, TelemetryState> a, Dictionary<string, TelemetryState> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other.State == pair.Value.State);
}
