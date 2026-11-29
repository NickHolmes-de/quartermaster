using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry.Decoding;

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

    private readonly Action<FrameFacts, DateTimeOffset>? _facts;
    private readonly AppLog? _log;

    private ProtoSchema? _schema;

    // The decoders of _schema, published with it once all are built; null when they could not be, so that the
    // build's frames are skipped rather than decoded with the previous build's decoders.
    private Decoders? _decoders;
    private Dictionary<string, TelemetryState>? _last;
    private FrameFacts? _lastFacts;
    private long _frames;
    private long _unrecognised;

    /// <param name="post">Runs work on the dispatcher, as <c>Dispatcher.Post</c> does.</param>
    /// <param name="readings">The readings the layer holds, whose steps the gate applies.</param>
    /// <param name="facts">Called on the dispatcher, before the signals and readings of the same frame are applied, with
    /// the facts of a frame that differ from the last frame's, and with the first frame's.</param>
    public TelemetryFeed(
        Action<Action> post,
        TelemetrySignalSource source,
        IEnumerable<Reading> readings,
        TimeProvider time,
        Action<FrameFacts, DateTimeOffset>? facts = null,
        AppLog? log = null)
    {
        _log = log;
        _post = post;
        _source = source;
        _gate = new ReadingGate(readings);
        _time = time;
        _facts = facts;
    }

    /// <summary>
    /// Takes one frame, a <c>TelemetryStreamResponse</c> of the build whose schema is given. The frame is decoded
    /// before this returns, and only what was decoded is posted, so that the stream's buffer may be reused at once.
    /// </summary>
    public void Frame(ProtoSchema schema, ReadOnlySpan<byte> frame)
    {
        var time = _time.GetUtcNow();
        Dictionary<string, TelemetryState> states;
        Dictionary<string, double?> readings;
        bool signalsChanged;
        FrameFacts? facts = null;
        lock (_lock)
        {
            if (!ReferenceEquals(schema, _schema))
            {
                _decoders = Build(schema);
                _schema = schema;
                _last = null;
                _lastFacts = null;
                _gate.Reset();
            }

            _frames++;
            if (_decoders is not { } decoders)
            {
                return;
            }

            _unrecognised += UnrecognisedFields.Count(schema, TelemetryClient.FrameMessage, frame);
            states = decoders.Signals.Decode(frame);
            readings = _gate.Filter(decoders.Readings.Decode(frame), time);
            signalsChanged = _last is null || !Same(_last, states);
            if (signalsChanged)
            {
                _last = states;
            }

            if (_facts is not null)
            {
                var decoded = decoders.Facts.Decode(frame);
                if (_lastFacts != decoded)
                {
                    _lastFacts = decoded;
                    facts = decoded;
                }
            }
        }

        if (!signalsChanged && readings.Count == 0 && facts is null)
        {
            return;
        }

        _post(() =>
        {
            if (facts is { } changed)
            {
                _facts!(changed, time);
            }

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

    /// <summary>
    /// How many fields of this stream's frames so far the build's definitions do not recognise, and which the
    /// decoders skipped (GAME-10).
    /// </summary>
    public long Unrecognised
    {
        get
        {
            lock (_lock)
            {
                return _unrecognised;
            }
        }
    }

    /// <summary>
    /// The stream stopped: its signals are released, and its readings turn unknown. The log gets how many frames it
    /// sent and how many of their fields were not recognised, as counts only (GAME-10, DATA-5).
    /// </summary>
    public void Ended()
    {
        long frames;
        long unrecognised;
        lock (_lock)
        {
            _last = null;
            _lastFacts = null;
            _gate.Reset();
            frames = _frames;
            unrecognised = _unrecognised;
            _frames = 0;
            _unrecognised = 0;
        }

        if (frames > 0)
        {
            _log?.Info($"The telemetry stream's {frames} frames held {unrecognised} fields the build's definitions do not recognise, which were skipped");
        }

        var time = _time.GetUtcNow();
        _post(() => _source.Ended(time));
    }

    /// <summary>
    /// The build's decoders, or null when one can't be built from its schema: the build's telemetry is then degraded,
    /// with no signal, reading or fact from it, and the log says so once, by the exception's type (DATA-6).
    /// </summary>
    private Decoders? Build(ProtoSchema schema)
    {
        try
        {
            return new Decoders(new TelemetrySignals(schema), new TelemetryReadings(schema), new TelemetryFacts(schema));
        }
        catch (Exception e)
        {
            _log?.Error("The telemetry definitions can't be decoded, so the build's frames are skipped", e);
            return null;
        }
    }

    /// <summary>The decoders built from one schema.</summary>
    private sealed record Decoders(TelemetrySignals Signals, TelemetryReadings Readings, TelemetryFacts Facts);

    /// <summary>Whether two frames give every signal the same state; an unnamed value equals any other.</summary>
    private static bool Same(Dictionary<string, TelemetryState> a, Dictionary<string, TelemetryState> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other.State == pair.Value.State);
}
