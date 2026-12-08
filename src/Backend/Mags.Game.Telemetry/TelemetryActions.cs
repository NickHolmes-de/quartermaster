using System.Collections.Frozen;
using Mags.Game.Input;
using Mags.Game.Telemetry.Grpc;
using Mags.Game.Telemetry.Protobuf;
using Mags.Logging;

namespace Mags.Game.Telemetry;

/// <summary>
/// The actions the game's telemetry service takes, for one game run (docs/telemetry-signals.md "Actions"). The list is
/// read with <c>ListTriggerableActions</c> the first time the service answers after the game's start
/// (<see cref="Answered"/>), and kept until its stop (<see cref="Reset"/>). The input queue runs an action of
/// it with <c>TriggerGameAction</c>, on the port that answered. The list is read off the dispatcher and the
/// queue runs on its own loop, so the list is one snapshot that is replaced whole.
/// </summary>
public sealed class TelemetryActions : IActionService, IDisposable
{
    /// <summary>How long a call may take, so that a service that hangs does not hold up the input queue.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(2);

    private readonly Func<int, GrpcClient> _client;
    private readonly AppLog _log;
    private readonly Lock _lock = new();

    private CancellationTokenSource _run = new();
    private bool _reading;

    /// <summary>The list read for this game run; null until it is read.</summary>
    private volatile Taken? _taken;

    /// <param name="client">A client for a port, as <see cref="GrpcClient.Loopback"/> makes it.</param>
    public TelemetryActions(Func<int, GrpcClient> client, AppLog log)
    {
        _client = client;
        _log = log;
    }

    /// <summary>
    /// Raised off the dispatcher once the list for this game run is known, an empty one included, and when it
    /// is forgotten at the game's stop.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Whether the list for this game run is known: read, or known to be empty, since the build's definitions
    /// lack the methods or the service refused the call.
    /// </summary>
    public bool IsKnown => _taken is not null;

    /// <summary>How many actions the service takes in this game run; null until the list is known.</summary>
    public int? Count => _taken?.Actions.Count;

    /// <summary>
    /// Reads the list, on the port that answered with the build's schema, unless it is known or being read.
    /// A call that fails (no answer, a broken reply) leaves it unknown, so that the next answer reads it.
    /// </summary>
    public void Answered(ProtoSchema schema, int port)
    {
        CancellationToken token;
        lock (_lock)
        {
            if (_taken is not null || _reading)
            {
                return;
            }

            _reading = true;
            token = _run.Token;
        }

        _ = ReadAsync(schema, port, token);
    }

    public TriggerableAction? Find(string name) => _taken?.Actions.GetValueOrDefault(name);

    public async Task<TriggerAnswer> TriggerAsync(string name, TimeSpan? hold, CancellationToken cancellationToken)
    {
        if (_taken is not { Client: { } client } taken)
        {
            throw new InvalidOperationException("The telemetry service takes no actions now.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CallTimeout);
        return await new TelemetryClient(client, taken.Schema).TriggerAsync(name, hold, timeout.Token);
    }

    /// <summary>Forgets the list at the game's stop, so that the next run reads its own.</summary>
    public void Reset()
    {
        Taken? taken;
        lock (_lock)
        {
            _run.Cancel();
            _run.Dispose();
            _run = new CancellationTokenSource();
            _reading = false;
            taken = _taken;
            _taken = null;
        }

        taken?.Client?.Dispose();
        if (taken is not null)
        {
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        Reset();
        _run.Dispose();
    }

    private async Task ReadAsync(ProtoSchema schema, int port, CancellationToken cancellationToken)
    {
        Taken? taken = null;
        GrpcClient? client = null;
        try
        {
            if (!TelemetryClient.HasActions(schema))
            {
                _log.Info("The game's telemetry definitions have no actions, so every action is sent as scan codes");
                taken = Taken.None;
                return;
            }

            client = _client(port);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CallTimeout);
            var actions = await new TelemetryClient(client, schema).ListActionsAsync(timeout.Token) ?? [];
            _log.Info($"The telemetry service takes {actions.Count} actions");
            taken = actions.Count == 0
                ? Taken.None
                : new Taken(client, schema, actions.DistinctBy(action => action.Name).ToFrozenDictionary(action => action.Name, StringComparer.Ordinal));
        }
        catch (GrpcException e)
        {
            // 4.10 LIVE answers UNIMPLEMENTED.
            _log.Info($"The telemetry service takes no actions ({e.Status.Code}), so every action is sent as scan codes");
            taken = Taken.None;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _log.Warning($"The telemetry service's actions can't be read, so they are read at its next answer: {AppLog.Describe(e)}");
        }
        catch (OperationCanceledException)
        {
            // The game stopped.
        }
        finally
        {
            var kept = false;
            lock (_lock)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    _reading = false;
                    if (taken is not null)
                    {
                        _taken = taken;
                        kept = true;
                    }
                }
            }

            if (!kept || taken?.Client != client)
            {
                client?.Dispose();
            }

            if (kept)
            {
                Changed?.Invoke();
            }
        }
    }

    /// <summary>The list of one game run, with the client for its port; no client when the list is empty.</summary>
    private sealed record Taken(GrpcClient? Client, ProtoSchema Schema, FrozenDictionary<string, TriggerableAction> Actions)
    {
        public static Taken None { get; } = new(null, ProtoSchema.Empty, FrozenDictionary<string, TriggerableAction>.Empty);
    }
}
