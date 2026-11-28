using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry;

/// <summary>
/// Runs the telemetry stream only while the game runs and something needs it, as the <c>Game.log</c> read does
/// (docs/telemetry.md "The Run"): a subscriber to a game signal or reading, or, until the service has
/// answered what it needs, a part that needs it to answer. When the last such subscriber goes, the stream
/// stops after <see cref="Linger"/>, so that a subscriber that is replaced, which goes before the new one
/// appears, does not stop and connect it again. It runs on the dispatcher.
/// </summary>
internal sealed class TelemetryRun
{
    /// <summary>How long the stream runs on after the last subscriber that needs it has gone.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

    private readonly GameStateLayer _layer;
    private readonly Func<GameInstall?> _install;
    private readonly Func<bool> _answerNeeded;
    private readonly Action<GameInstall> _start;
    private readonly Action _stop;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Action<Action> _post;

    private bool _running;
    private CancellationTokenSource? _lingering;

    /// <param name="install">The running game's install; null while the game does not run.</param>
    /// <param name="answerNeeded">Whether something needs the service to answer once, for its list of actions or to show that it answers.</param>
    /// <param name="start">Starts the stream, as <see cref="TelemetryConnection.Start"/> does.</param>
    /// <param name="stop">Stops it, as <see cref="TelemetryConnection.Stop"/> does.</param>
    /// <param name="delay">Waits, as <see cref="Task.Delay(TimeSpan, CancellationToken)"/> does.</param>
    /// <param name="post">Runs work on the dispatcher, as <c>Dispatcher.Post</c> does.</param>
    public TelemetryRun(
        GameStateLayer layer,
        Func<GameInstall?> install,
        Func<bool> answerNeeded,
        Action<GameInstall> start,
        Action stop,
        Func<TimeSpan, CancellationToken, Task> delay,
        Action<Action> post)
    {
        _layer = layer;
        _install = install;
        _answerNeeded = answerNeeded;
        _start = start;
        _stop = stop;
        _delay = delay;
        _post = post;
        layer.SubscriptionsChanged += Update;
    }

    /// <summary>
    /// Whether the stream is needed: something subscribes to a signal other than <c>game_status</c>, which the
    /// process gives, or to a reading, or something needs the service to answer once: for the list of actions, which
    /// is read once the stream answers, or to show that it answers.
    /// </summary>
    private bool Needed =>
        _answerNeeded()
        || _layer.Signals.Any(signal => signal.Id != GameSignals.GameStatus && _layer.IsSubscribed(signal.Id))
        || _layer.Readings.Any(reading => _layer.IsReadingSubscribed(reading.Id));

    /// <summary>
    /// Starts or stops the stream for the game's state and the subscribers now; called at each change of either, and
    /// when the list of actions becomes known.
    /// </summary>
    public void Update()
    {
        if (_install() is not { } install)
        {
            CancelLinger();
            Stop();
        }
        else if (Needed)
        {
            CancelLinger();
            _running = true;
            _start(install);
        }
        else if (_running && _lingering is null)
        {
            var lingering = new CancellationTokenSource();
            _lingering = lingering;
            _ = LingerAsync(lingering);
        }
    }

    private async Task LingerAsync(CancellationTokenSource lingering)
    {
        try
        {
            await _delay(Linger, lingering.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _post(() =>
        {
            if (_lingering == lingering)
            {
                _lingering = null;
                lingering.Dispose();
                Stop();
            }
        });
    }

    private void CancelLinger()
    {
        if (_lingering is { } lingering)
        {
            _lingering = null;
            lingering.Cancel();
            lingering.Dispose();
        }
    }

    private void Stop()
    {
        _running = false;
        _stop();
    }
}
