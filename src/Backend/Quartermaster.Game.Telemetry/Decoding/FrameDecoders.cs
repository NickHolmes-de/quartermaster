using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// One schema's decoding: the tree the three decoders register their fields in, the decoders, the reading gate, and
/// the buffers they reuse, so that a frame is walked once and costs no allocation while it changes nothing
/// (docs/telemetry-stream.md "The Feed"). It keeps the last frame's signals and facts, and what the gate published. The
/// feed calls it under its lock, since its buffers are reused from frame to frame.
/// </summary>
internal sealed class FrameDecoders
{
    private readonly FrameTree _tree;
    private readonly ReadingGate _gate;
    private readonly double?[] _readings;
    private readonly ReadingChange[] _changes;

    // The signals' states of this frame and of the last one that changed one, swapped at each change.
    private TelemetryState?[] _states;
    private TelemetryState?[] _lastStates;
    private bool _hasLast;
    private FrameFacts? _lastFacts;

    /// <summary>Builds the decoders from a schema; throws when one can't be built from it.</summary>
    /// <param name="readings">The readings the layer holds, whose steps the gate applies.</param>
    public FrameDecoders(ProtoSchema schema, IEnumerable<Reading> readings)
    {
        _tree = new FrameTree(schema);
        Signals = new TelemetrySignals(schema, _tree);
        Readings = new TelemetryReadings(schema, _tree);
        Facts = new TelemetryFacts(schema, _tree);
        _gate = new ReadingGate(readings, Readings.Readings);
        _states = new TelemetryState?[Signals.Signals.Count];
        _lastStates = new TelemetryState?[Signals.Signals.Count];
        _readings = new double?[Readings.Readings.Count];
        _changes = new ReadingChange[Readings.Readings.Count];
    }

    public TelemetrySignals Signals { get; }

    public TelemetryReadings Readings { get; }

    public TelemetryFacts Facts { get; }

    /// <summary>
    /// Decodes a frame received at <paramref name="time"/> in one walk, and gives what it changed: the signals' states
    /// when any differs from the last frame's, the readings the gate let through, and the facts when they differ,
    /// each null when unchanged. The first frame's signals and facts are a change. What it gives is the caller's to
    /// post: nothing in it is reused.
    /// </summary>
    /// <param name="withFacts">Whether the facts are wanted, so that a feed without a callback skips them.</param>
    public FrameChanges Decode(ReadOnlySpan<byte> frame, DateTimeOffset time, bool withFacts)
    {
        var values = _tree.Walk(frame);

        Dictionary<string, TelemetryState>? states = null;
        Signals.Read(values, _states);
        if (!_hasLast || !Same(_states, _lastStates))
        {
            states = Signals.ByName(_states);
            (_lastStates, _states) = (_states, _lastStates);
            _hasLast = true;
        }

        Readings.Read(values, _readings);
        var count = _gate.Filter(_readings, _changes, time);
        var readings = count > 0 ? _changes.AsSpan(0, count).ToArray() : null;

        FrameFacts? facts = null;
        if (withFacts)
        {
            var decoded = Facts.Read(values, frame);
            if (_lastFacts != decoded)
            {
                _lastFacts = decoded;
                facts = decoded;
            }
        }

        return new FrameChanges(values.Unrecognised, states, readings, facts);
    }

    /// <summary>Forgets the last frame and what the gate published, as the stream's end does.</summary>
    public void Forget()
    {
        _hasLast = false;
        _lastFacts = null;
        _gate.Reset();
    }

    /// <summary>Whether two frames give every signal the same state; an unnamed value equals any other.</summary>
    private static bool Same(ReadOnlySpan<TelemetryState?> a, ReadOnlySpan<TelemetryState?> b)
    {
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i]?.State != b[i]?.State || a[i].HasValue != b[i].HasValue)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// What one frame changed, as <see cref="FrameDecoders.Decode"/> gives it: each part null when unchanged.
/// </summary>
/// <param name="Unrecognised">How many of its fields the schema does not recognise (GAME-10).</param>
/// <param name="Signals">Every signal's state, by name, when any changed.</param>
/// <param name="Readings">The readings the gate let through, by their index among the build's readings.</param>
/// <param name="Facts">The facts, when they changed.</param>
internal readonly record struct FrameChanges(
    int Unrecognised,
    Dictionary<string, TelemetryState>? Signals,
    ReadingChange[]? Readings,
    FrameFacts? Facts)
{
    /// <summary>Whether the frame changed nothing to post.</summary>
    public bool None => Signals is null && Readings is null && Facts is null;
}
