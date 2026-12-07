using Quartermaster.Game.Telemetry.Layer;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.GameState;
using Quartermaster.Logging;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// Decodes the stream's frames off the dispatcher, and posts to it only a frame that changes a signal or
/// that a reading's gate lets through, so that 17 frames a second cost the dispatcher nothing while nothing a
/// subscriber shows changes (docs/telemetry-stream.md "The Feed"). The connection calls it from its own thread; a lock keeps a
/// run that is stopping apart from the next.
/// </summary>
public sealed class TelemetryFeed
{
    private readonly Action<Action> _post;
    private readonly TelemetrySignalSource _source;
    private readonly TimeProvider _time;
    private readonly List<Reading> _readings;
    private readonly Lock _lock = new();

    private readonly Action<FrameFacts, DateTimeOffset>? _facts;
    private readonly AppLog? _log;

    private ProtoSchema? _schema;

    // The decoders of _schema, published with it once all are built; null when they could not be, so that the
    // build's frames are skipped rather than decoded with the previous build's decoders.
    private FrameDecoders? _decoders;
    private long _frames;
    private long _unrecognised;

    // The UTC ticks of the last frame decoded, 0 before the first; read and written with Interlocked, so that any
    // thread may read it without the lock.
    private long _lastFrameTicks;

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
        _readings = [.. readings];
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
        FrameChanges changes;
        IReadOnlyList<string> names;
        lock (_lock)
        {
            if (!ReferenceEquals(schema, _schema))
            {
                _decoders = Build(schema);
                _schema = schema;
            }

            _frames++;
            if (_decoders is not { } decoders)
            {
                return;
            }

            changes = decoders.Decode(frame, time, _facts is not null);
            names = decoders.Readings.Readings;
            _unrecognised += changes.Unrecognised;
            Interlocked.Exchange(ref _lastFrameTicks, time.UtcTicks);
        }

        if (!changes.None)
        {
            Post(changes, names, time);
        }
    }

    /// <summary>
    /// How long a reader waits with no frame before it takes the state as unknown, so that a stream that stalled
    /// without ending is told from one where nothing changed (docs/game.md "The Game-State Layer").
    /// </summary>
    public static TimeSpan StalledAfter { get; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The time of the last frame decoded, by the feed's clock, or null before the first; readable from any thread.
    /// A frame skipped because its build's decoders could not be built is not decoded. It is kept past the stream's
    /// end, which turns the readings unknown in any case.
    /// </summary>
    public DateTimeOffset? LastFrame =>
        Interlocked.Read(ref _lastFrameTicks) is var ticks and not 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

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
            _decoders?.Forget();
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
    /// Posts what a frame changed. It is a method of its own, so that what the posted work captures is made only for
    /// a frame that posts: the facts' callback first, then the signals, then the readings.
    /// </summary>
    private void Post(FrameChanges changes, IReadOnlyList<string> names, DateTimeOffset time) =>
        _post(() =>
        {
            if (changes.Facts is { } facts)
            {
                _facts!(facts, time);
            }

            if (changes.Signals is { } states)
            {
                _source.Apply(states, time);
            }

            if (changes.Readings is { } readings)
            {
                _source.ApplyReadings(names, readings, time);
            }
        });

    /// <summary>
    /// The build's decoders, or null when one can't be built from its schema: the build's telemetry is then degraded,
    /// with no signal, reading or fact from it, and the log says so once, by the exception's type (DATA-6).
    /// </summary>
    private FrameDecoders? Build(ProtoSchema schema)
    {
        try
        {
            return new FrameDecoders(schema, _readings);
        }
        catch (Exception e)
        {
            _log?.Error("The telemetry definitions can't be decoded, so the build's frames are skipped", e);
            return null;
        }
    }
}
