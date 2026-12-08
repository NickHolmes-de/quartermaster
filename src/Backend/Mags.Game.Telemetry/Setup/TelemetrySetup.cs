using System.Globalization;
using System.Security;
using System.Text;
using Mags.Logging;

namespace Mags.Game.Telemetry.Setup;

/// <summary>What the app shows of telemetry (docs/telemetry.md "The Setup Check").</summary>
public enum TelemetryStatus
{
    /// <summary>No folder is known, so nothing was checked.</summary>
    Unknown,

    /// <summary>A line in <c>user.cfg</c> or the variable is missing, and the service has not answered.</summary>
    Off,

    /// <summary>The lines and the variable are there, and the service has not answered since the game started.</summary>
    On,

    /// <summary>The service has answered since the game started, whatever the check found.</summary>
    Answering,
}

/// <summary>One line of <c>user.cfg</c> the service needs.</summary>
public sealed record SetupLine(string Setting, string Value)
{
    public string Text => $"{Setting} = {Value}";
}

/// <summary>What one check found for one install.</summary>
/// <param name="Missing">The lines of <see cref="TelemetrySetup.Lines"/> that are not in effect, in their order.</param>
/// <param name="VariableMissing">Whether the user's <c>GRPC_CLIENT_SERVER_ENABLED</c> is not <c>true</c>.</param>
/// <param name="Error">Why <c>user.cfg</c> can't be read; null when it was read or is missing.</param>
public sealed record SetupCheck(GameInstall Install, IReadOnlyList<SetupLine> Missing, bool VariableMissing, string? Error)
{
    public bool IsOn => Error is null && Missing.Count == 0 && !VariableMissing;

    /// <summary>Whether the line that lets the service take actions is missing, so that commands are off whatever the build.</summary>
    public bool ActionsLineMissing => Missing.Contains(TelemetrySetup.ActionsLine);
}

/// <summary>
/// Checks whether the game's telemetry service is switched on, and adds what is missing at the player's click,
/// never on its own (ADR 0003, docs/telemetry.md "The Setup Check"): the lines in the channel's
/// <c>user.cfg</c>, and the user's environment variable <c>GRPC_CLIENT_SERVER_ENABLED</c>. It runs on the
/// dispatcher, but for the adding, which runs off it.
/// </summary>
public sealed class TelemetrySetup
{
    public const string VariableName = "GRPC_CLIENT_SERVER_ENABLED";

    public const string VariableValue = "true";

    /// <summary>The line that lets the service take actions, needed for commands alone.</summary>
    public static readonly SetupLine ActionsLine = new("server.game.telemetry.trigger.actions.enabled", "1");

    /// <summary>
    /// The lines the service needs, in the order they are added. The port is in effect whatever port it names,
    /// since 4.10 LIVE listens on 2942 anyway; each other line only with its value.
    /// </summary>
    public static readonly IReadOnlyList<SetupLine> Lines =
    [
        new("grpc.client.server.enabled", "1"),
        new(TelemetryPorts.PortSetting, "50051"),
        new("server.game.telemetry.enabled", "1"),
        ActionsLine,
    ];

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// How long after the first join of a server, in a run that follows an adding, the restart's words are said again if
    /// the service has not answered, since the launcher may not have been quit (ADR 0051). It runs from the join, since
    /// the service answers only once the player is loaded in, so that a slow load asks for no needless restart.
    /// </summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromMinutes(2);

    private readonly Func<GameInstall?> _install;
    private readonly IUserEnvironment _environment;
    private readonly Func<bool> _shown;
    private readonly Action<Action> _post;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly AppLog _log;

    private bool _running;

    // Whether something was added and the service has not answered since, so that each run is watched for its answer;
    // and the watch of the run now, started at its first join of a server and cancelled at the game's stop.
    private bool _answerOwed;
    private CancellationTokenSource? _watch;

    // The adding running, so that a second ask waits on it rather than starting another.
    private Task<AddResult>? _adding;

    /// <param name="install">The game's folder now, as <see cref="GameDetection.Install"/> gives it.</param>
    /// <param name="shown">Whether something shows the setup, so that the check at the game's start runs only for one.</param>
    /// <param name="post">Runs work on the dispatcher, as <c>Dispatcher.Post</c> does.</param>
    /// <param name="delay">Waits, as <see cref="Task.Delay(TimeSpan, CancellationToken)"/> does.</param>
    internal TelemetrySetup(
        Func<GameInstall?> install,
        IUserEnvironment environment,
        Func<bool> shown,
        Action<Action> post,
        Func<TimeSpan, CancellationToken, Task> delay,
        AppLog log)
    {
        _install = install;
        _environment = environment;
        _shown = shown;
        _post = post;
        _delay = delay;
        _log = log;
    }

    /// <summary>The setup for the Windows user's own environment variables, waiting on the system's clock.</summary>
    /// <inheritdoc cref="TelemetrySetup(Func{GameInstall?}, IUserEnvironment, Func{bool}, Action{Action}, Func{TimeSpan, CancellationToken, Task}, AppLog)"/>
    public static TelemetrySetup ForTheUser(Func<GameInstall?> install, Func<bool> shown, Action<Action> post, AppLog log) =>
        new(install, new WindowsUserEnvironment(), shown, post, Task.Delay, log);

    /// <summary>Raised on the dispatcher after each check, answer, and start and end of an adding.</summary>
    public event Action? Changed;

    /// <summary>The last check; null when no folder was known then, or none ran.</summary>
    public SetupCheck? Last { get; private set; }

    /// <summary>Whether the service has answered since the game started; false while it does not run.</summary>
    public bool HasAnswered { get; private set; }

    /// <summary>Whether something was added since the game last started, which the game reads only at its start.</summary>
    public bool RestartNeeded { get; private set; }

    /// <summary>
    /// Whether <see cref="AnswerWait"/> has passed since the first join of a server in a run that followed an adding, and
    /// the service has not answered, so that the restart's words are said again; until it answers or the game starts again.
    /// </summary>
    public bool RestartAgain { get; private set; }

    /// <summary>Whether the restart's words are said: until the game's next start after an adding, and again after it as <see cref="RestartAgain"/> says.</summary>
    public bool SaysRestart => RestartNeeded || RestartAgain;

    public bool IsAdding => _adding is not null;

    /// <summary>Why the last adding failed; null when it did not, or none ran.</summary>
    public AddFailure? AddError { get; private set; }

    public TelemetryStatus State =>
        HasAnswered ? TelemetryStatus.Answering
        : Last is not { } check ? TelemetryStatus.Unknown
        : check.IsOn ? TelemetryStatus.On
        : TelemetryStatus.Off;

    /// <summary>Reads <c>user.cfg</c> and the variable for the folder now.</summary>
    public void Check()
    {
        Last = _install() is { } install ? Read(install, _environment) : null;
        Changed?.Invoke();
    }

    /// <summary>
    /// The game started or stopped, or its folder changed. A start means that what was added is read, and a
    /// stop that the service no longer answers. It checks again while something shows the setup.
    /// </summary>
    public void GameChanged(bool running)
    {
        if (running && !_running)
        {
            RestartNeeded = false;
            RestartAgain = false;
            StopWatching();
        }

        if (!running)
        {
            HasAnswered = false;
            StopWatching();
        }

        _running = running;
        if (_shown())
        {
            Check();
        }
    }

    /// <summary>
    /// The player joined a server, as <c>Game.log</c> says. The first join of a run that follows an adding starts the
    /// wait of <see cref="AnswerWait"/>; a later join of the run, as at a change of server, leaves it running.
    /// </summary>
    public void JoinedServer()
    {
        if (_running && _answerOwed && !HasAnswered && _watch is null)
        {
            Watch();
        }
    }

    /// <summary>The service answered a call of the stream; it counts only while the game runs.</summary>
    public void Answered()
    {
        if (!_running || HasAnswered)
        {
            return;
        }

        HasAnswered = true;
        _answerOwed = false;
        RestartAgain = false;
        StopWatching();
        Changed?.Invoke();
    }

    /// <summary>
    /// Adds what is missing, off the dispatcher, then checks again; its result once the dispatcher has taken it. While
    /// it adds already, the adding running. With no folder known it adds nothing and fails.
    /// </summary>
    public Task<AddResult> Add()
    {
        if (_adding is { } adding)
        {
            return adding;
        }

        if (_install() is not { } install)
        {
            _log.Warning("Telemetry's setup added nothing, since no game folder is found");
            return Task.FromResult(new AddResult(0, Variable: false, AddFailure.Failed));
        }

        AddError = null;
        var ended = new TaskCompletionSource<AddResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _adding = ended.Task;

        // Started before the change is told, so that a handler that throws can't leave the setup adding with nothing to end it.
        _ = AddAsync(install, ended);
        Changed?.Invoke();
        return ended.Task;
    }

    /// <summary>The lines of <see cref="Lines"/> that <c>user.cfg</c>'s lines do not put in effect.</summary>
    public static IReadOnlyList<SetupLine> MissingLines(IReadOnlyList<string> lines) => MissingLinesIn(string.Join('\n', lines));

    /// <summary>Whether the variable's value switches the service on.</summary>
    public static bool IsVariableSet(string? value) => string.Equals(value?.Trim(), VariableValue, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The text to append to <c>user.cfg</c> for <paramref name="lines"/>: one line each, with the file's line
    /// ends (CRLF when it has none), after a line end when the file does not end with one. Appended, it leaves
    /// every byte of the file as it was, and a later line wins in the game, so that a line setting 0 is overridden.
    /// </summary>
    public static string Addition(string existing, IReadOnlyList<SetupLine> lines)
    {
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var newline = existing.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : existing.Contains('\n', StringComparison.Ordinal) ? "\n" : "\r\n";
        var text = new StringBuilder();
        if (existing.Length > 0 && !existing.EndsWith('\n'))
        {
            text.Append(newline);
        }

        foreach (var line in lines)
        {
            text.Append(line.Text).Append(newline);
        }

        return text.ToString();
    }

    /// <summary>What is missing for <paramref name="install"/> now.</summary>
    internal static SetupCheck Read(GameInstall install, IUserEnvironment environment)
    {
        IReadOnlyList<SetupLine> missing;
        string? error = null;
        try
        {
            missing = MissingLinesIn(ReadText(UserConfig.PathOf(install))?.Text ?? string.Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            missing = [];
            error = $"user.cfg can't be read: {e.Message}";
        }

        return new SetupCheck(install, missing, !IsVariableSet(environment.Get(VariableName)), error);
    }

    /// <summary>
    /// Appends the missing lines to <c>user.cfg</c>, creating it when it is missing, in the file's own encoding,
    /// then sets the variable when it is not set. What it added is kept in <paramref name="added"/> as it goes, so that
    /// a failure of the variable's write still tells of the lines written before it.
    /// </summary>
    internal static void AddTo(GameInstall install, IUserEnvironment environment, AppLog log, Added added)
    {
        var path = UserConfig.PathOf(install);
        var (text, encoding) = ReadText(path) ?? (string.Empty, Utf8);
        var missing = MissingLinesIn(text);
        if (missing.Count > 0)
        {
            using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            file.Write(encoding.GetBytes(Addition(text, missing)));
            added.Lines = missing.Count;
            log.Info($"Telemetry's setup added {missing.Count} lines to the {install.Channel} user.cfg");
        }

        if (!IsVariableSet(environment.Get(VariableName)))
        {
            environment.Set(VariableName, VariableValue);
            added.Variable = true;
            log.Info($"Telemetry's setup set {VariableName} for the user");
        }
    }

    /// <summary>What an adding has written so far.</summary>
    internal sealed class Added
    {
        /// <summary>How many lines it appended to <c>user.cfg</c>.</summary>
        public int Lines { get; set; }

        /// <summary>Whether it set the variable.</summary>
        public bool Variable { get; set; }

        /// <summary>Whether it wrote anything, which the game reads only at its next start.</summary>
        public bool Any => Lines > 0 || Variable;
    }

    /// <summary>The lines missing from the file's <paramref name="text"/>, read as spans, its lines split at <c>\n</c>.</summary>
    private static List<SetupLine> MissingLinesIn(string text) => [.. Lines.Where(line => !InEffect(text, line))];

    private static bool InEffect(string text, SetupLine line) =>
        line.Setting == TelemetryPorts.PortSetting
            ? TelemetryPorts.FromText(text) is not null
            : UserConfig.TryLast(text, line.Setting, out var value) && text.AsSpan(value).SequenceEqual(line.Value);

    /// <summary>The file's text and its encoding, from its byte order mark; null when it is missing.</summary>
    private static (string Text, Encoding Encoding)? ReadText(string path)
    {
        try
        {
            using var reader = new StreamReader(path, Utf8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            return (text, reader.CurrentEncoding);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Adds off the dispatcher, and always comes back to it, whatever is thrown, so that the setup never stays
    /// adding. An exception is logged by its type (DATA-6), never its message, which may name a path, and kept as a
    /// failure from a fixed set; the result is given once the dispatcher has taken it.
    /// </summary>
    private async Task AddAsync(GameInstall install, TaskCompletionSource<AddResult> ended)
    {
        var added = new Added();
        AddFailure? failure = null;
        try
        {
            await Task.Run(() => AddTo(install, _environment, _log, added));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            failure = AddFailure.NotWritten;
            _log.Warning($"Telemetry's setup could not add what is missing: {AppLog.Describe(e)}");
        }
        catch (Exception e)
        {
            failure = AddFailure.Failed;
            _log.Error("Telemetry's setup failed to add what is missing", e);
        }
        finally
        {
            _post(() =>
            {
                _adding = null;
                AddError = failure;
                if (added.Any)
                {
                    RestartNeeded = true;
                    _answerOwed = true;
                }

                Check();
                ended.TrySetResult(new AddResult(added.Lines, added.Variable, failure));
            });
        }
    }

    /// <summary>
    /// On the dispatcher, at the first join of a server in a run that follows an adding: waits <see cref="AnswerWait"/>,
    /// then says the restart's words again if the service has not answered in this run.
    /// </summary>
    private void Watch()
    {
        StopWatching();
        var watch = new CancellationTokenSource();
        _watch = watch;
        _ = WatchAsync(watch);
    }

    private async Task WatchAsync(CancellationTokenSource watch)
    {
        try
        {
            await _delay(AnswerWait, watch.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _post(() =>
        {
            if (!ReferenceEquals(_watch, watch) || watch.IsCancellationRequested || HasAnswered || !_running)
            {
                return;
            }

            RestartAgain = true;
            _log.Info($"The telemetry service has not answered {AnswerWait.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes after the player joined a server, so the restart is asked for again");
            Changed?.Invoke();
        });
    }

    private void StopWatching()
    {
        _watch?.Cancel();
        _watch?.Dispose();
        _watch = null;
    }
}

/// <summary>Why adding what telemetry needs failed: a fixed set, so that no path or message is shown or sent.</summary>
public enum AddFailure
{
    /// <summary><c>user.cfg</c> or the variable could not be written, as when the folder is read-only or gone.</summary>
    NotWritten,

    /// <summary>It failed for another reason, which the log names by the exception's type, or no folder is known.</summary>
    Failed,
}

/// <summary>What an adding wrote: the lines appended to <c>user.cfg</c> and whether it set the variable, and why it failed, or null.</summary>
public sealed record AddResult(int Lines, bool Variable, AddFailure? Failure);
