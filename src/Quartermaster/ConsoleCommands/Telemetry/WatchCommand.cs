using System.CommandLine;
using System.CommandLine.Parsing;
using System.Diagnostics;
using System.Globalization;
using Quartermaster.App;
using Quartermaster.Game;
using Quartermaster.Game.Telemetry;
using Quartermaster.Game.Telemetry.Grpc;
using Quartermaster.Game.Telemetry.Protobuf;
using Quartermaster.Logging;

namespace Quartermaster.ConsoleCommands.Telemetry;

/// <summary>
/// <c>Quartermaster.exe telemetry-watch [--seconds N] [--port N] [--strings] [&lt;channel folder | exe&gt;]</c>:
/// connects to the running game's telemetry service, lists the actions it takes, and reads its stream
/// until the game stops, the seconds given pass or Ctrl+C, then prints each field path a frame held, with its type and how
/// often it changed (docs/telemetry.md "Watching the Stream"). It is for the developer, and writes to the
/// console, never to the app's log.
/// </summary>
internal static class WatchCommand
{
    public const string Name = "telemetry-watch";

    /// <summary>The command, with its options and argument, for the root command (ADR 0007).</summary>
    public static Command Create()
    {
        var seconds = new Option<int?>("--seconds")
        {
            Description = "Stop after this many seconds.",
            HelpName = "N",
            CustomParser = result => Number(result, 1, int.MaxValue),
        };
        var port = new Option<int?>("--port")
        {
            Description = "Connect on this port only, in place of the channel's.",
            HelpName = "N",
            CustomParser = result => Number(result, 1, 65535),
        };
        var strings = new Option<bool>("--strings") { Description = "Show the values of text fields, which may be personal data." };
        var record = new Option<string?>("--record")
        {
            Description = "Also write a capture of the session to this new file, for summarise-session. It holds the balance, which is personal data.",
            HelpName = "file",
        };
        var folder = SchemaCommand.FolderArgument();
        var command = new Command(Name, "Read the running game's telemetry stream until the game stops, the seconds pass or Ctrl+C, and sum up its fields.")
        {
            seconds,
            port,
            strings,
            record,
            folder,
        };
        command.SetAction((parse, _) => RunAsync(new Options(parse.GetValue(seconds), parse.GetValue(port), parse.GetValue(strings), parse.GetValue(record), parse.GetValue(folder))));
        return command;
    }

    /// <summary>
    /// Exits 0 when frames were read, 1 when none were, and 2 when no game is found or its definitions
    /// have no stream.
    /// </summary>
    private static async Task<int> RunAsync(Options options)
    {
        var install = SchemaCommand.FindInstall(options.Folder);
        if (install is null)
        {
            await Console.Error.WriteLineAsync(SchemaCommand.NoGame(options.Folder));
            return AppCommands.WrongArguments;
        }

        CaptureWriter? capture = null;
        if (options.Record is { } recordPath)
        {
            try
            {
                capture = new CaptureWriter(recordPath, TimeProvider.System.GetUtcNow());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                await Console.Error.WriteLineAsync($"Cannot start the capture, which must be a new file: {e.Message}");
                return AppCommands.WrongArguments;
            }
        }

        using var captureScope = capture;
        using var log = new AppLog(Console.Out, TimeProvider.System, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var exe = TelemetryDefinitions.ExecutablePath(install);
        var build = File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).ProductVersion : null;
        var schema = (await new TelemetryDefinitions(AppFolder.Cache, log).LoadAsync(install, CancellationToken.None)).Schema;
        if (!TelemetryClient.HasStream(schema))
        {
            await Console.Error.WriteLineAsync($"The definitions of {install.Channel} {build} have no {TelemetryClient.StreamMethod}.");
            return AppCommands.WrongArguments;
        }

        IReadOnlyList<int> ports = options.Port is { } port ? [port] : TelemetryPorts.For(install);
        Console.WriteLine($"Watching the telemetry of {install.Channel} {build} on port {string.Join(", ", ports)}. Ctrl+C stops.");

        using var stop = new CancellationTokenSource();
        if (options.Seconds is { } seconds)
        {
            stop.CancelAfter(TimeSpan.FromSeconds(seconds));
        }

        using var ctrlC = new CtrlC(stop, handler => Console.CancelKeyPress += handler, handler => Console.CancelKeyPress -= handler);

        var tally = new FrameTally();
        var timer = Stopwatch.StartNew();
        var actionsListed = false;
        using var connection = new TelemetryConnection(
            (_, _) => Task.FromResult(schema),
            _ => ports,
            GrpcClient.Loopback,
            Task.Delay,
            (_, frame) => Print(tally, FrameFields.Read(schema, TelemetryClient.FrameMessage, frame), frame.Length, timer.Elapsed, options.Strings, capture),
            log);
        connection.Answered += (answeredSchema, answeredPort) =>
        {
            if (!actionsListed)
            {
                actionsListed = true;
                _ = ListActionsAsync(answeredSchema, answeredPort, stop.Token);
            }
        };

        connection.Start(install);
        await WaitAsync(stop.Token);

        connection.Stop();
        await connection.Running;
        var elapsed = timer.Elapsed.TotalSeconds;
        Console.WriteLine();
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{tally.Frames} frames in {elapsed:0} s, {tally.FramesPerSecond ?? 0:0.0} a second while the stream ran, {(tally.Frames == 0 ? 0 : tally.Bytes / tally.Frames)} bytes on average, {tally.LargestFrame} at most"));
        Console.Write(tally.Summary(options.Strings));
        return tally.Frames > 0 ? 0 : 1;
    }

    /// <summary>
    /// Waits until the stop, or until the game, once seen running, stops, so that a session ends with the
    /// game and needs no Ctrl+C. It looks for the game's process every 5 s, as the app's check does,
    /// without touching it (docs/game.md "Reading the Process").
    /// </summary>
    private static async Task WaitAsync(CancellationToken stop)
    {
        var process = new WindowsGameProcess();
        var seen = false;
        try
        {
            while (true)
            {
                var running = process.Find() is not null;
                if (seen && !running)
                {
                    Console.WriteLine("The game stopped.");
                    return;
                }

                seen |= running;
                await Task.Delay(TimeSpan.FromSeconds(5), stop);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Adds a frame to the tally and prints, with the time, each enum, flag and part of the frame that
    /// appeared, changed or went missing, so that the session can be followed as it is played.
    /// </summary>
    private static void Print(FrameTally tally, List<FieldValue> values, int frameBytes, TimeSpan elapsed, bool withText, CaptureWriter? capture)
    {
        foreach (var (path, kind, value) in tally.Add(values, frameBytes, elapsed))
        {
            capture?.Write(elapsed, path, kind, value);
            var shown = kind is FieldKind.Enum or FieldKind.Bool
                || (kind == FieldKind.Message && !path.Contains('[', StringComparison.Ordinal))
                || (kind == FieldKind.Text && withText);
            if (shown)
            {
                var time = elapsed.ToString(@"mm\:ss\.f", CultureInfo.InvariantCulture);
                Console.WriteLine(value is null ? $"{time}  {path} missing" : kind == FieldKind.Message ? $"{time}  {path}" : $"{time}  {path} = {value}");
            }
        }
    }

    /// <summary>
    /// Lists the actions the service takes. When the definitions have no <c>ListTriggerableActions</c>, it
    /// calls the method anyway and prints the service's answer, so that a build that takes actions its
    /// definitions do not name shows.
    /// </summary>
    private static async Task ListActionsAsync(ProtoSchema schema, int port, CancellationToken cancellationToken)
    {
        using var grpc = GrpcClient.Loopback(port);
        try
        {
            var actions = await new TelemetryClient(grpc, schema).ListActionsAsync(cancellationToken);
            if (actions is null)
            {
                Console.WriteLine($"The definitions have no {TelemetryClient.ListActionsMethod}; calling it anyway.");
                var response = await grpc.UnaryAsync(GrpcClient.MethodPath(TelemetryDefinitions.ServiceName, TelemetryClient.ListActionsMethod), ReadOnlyMemory<byte>.Empty, cancellationToken);
                Console.WriteLine($"{TelemetryClient.ListActionsMethod} answered OK with {response.Length} bytes.");
                return;
            }

            Console.WriteLine($"{actions.Count} actions:");
            foreach (var group in actions.GroupBy(action => action.Category))
            {
                var names = group.Select(action => action.Holdable ? action.Name + " (holdable)" : action.Name);
                Console.WriteLine($"  {(group.Key.Length == 0 ? "(no category)" : group.Key)}: {string.Join(", ", names)}");
            }
        }
        catch (Exception e) when (e is GrpcException or HttpRequestException or IOException or InvalidDataException)
        {
            Console.WriteLine($"{TelemetryClient.ListActionsMethod} failed: {e.Message}");
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// An option's number: digits only, from <paramref name="minimum"/> to <paramref name="maximum"/>, or
    /// else a parse error.
    /// </summary>
    private static int? Number(ArgumentResult result, int minimum, int maximum)
    {
        var text = result.Tokens.Count == 1 ? result.Tokens[0].Value : "";
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= minimum && number <= maximum)
        {
            return number;
        }

        var option = (result.Parent as OptionResult)?.Option.Name;
        result.AddError(string.Create(CultureInfo.InvariantCulture, $"{option} takes a number from {minimum} to {maximum}, not '{text}'."));
        return null;
    }

    /// <summary>
    /// Cancels the stop at Ctrl+C until disposed, when its handler is removed, so that a later Ctrl+C does not cancel
    /// a source that is disposed. It is declared after the source, so that it is disposed first.
    /// </summary>
    internal sealed class CtrlC : IDisposable
    {
        private readonly ConsoleCancelEventHandler _handler;
        private readonly Action<ConsoleCancelEventHandler> _remove;

        /// <param name="add">Adds the handler, as <c>Console.CancelKeyPress +=</c> does.</param>
        /// <param name="remove">Removes it, as <c>Console.CancelKeyPress -=</c> does.</param>
        public CtrlC(CancellationTokenSource stop, Action<ConsoleCancelEventHandler> add, Action<ConsoleCancelEventHandler> remove)
        {
            _handler = (_, e) =>
            {
                e.Cancel = true;
                stop.Cancel();
            };
            _remove = remove;
            add(_handler);
        }

        public void Dispose() => _remove(_handler);
    }

    private sealed record Options(int? Seconds, int? Port, bool Strings, string? Record, string? Folder);
}
