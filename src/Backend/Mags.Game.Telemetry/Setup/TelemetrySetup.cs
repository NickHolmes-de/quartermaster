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

    private readonly Func<GameInstall?> _install;
    private readonly IUserEnvironment _environment;
    private readonly Func<bool> _shown;
    private readonly Action<Action> _post;
    private readonly AppLog _log;

    private bool _running;

    /// <param name="install">The game's folder now, as <see cref="GameDetection.Install"/> gives it.</param>
    /// <param name="shown">Whether something shows the setup, so that the check at the game's start runs only for one.</param>
    /// <param name="post">Runs work on the dispatcher, as <c>Dispatcher.Post</c> does.</param>
    internal TelemetrySetup(Func<GameInstall?> install, IUserEnvironment environment, Func<bool> shown, Action<Action> post, AppLog log)
    {
        _install = install;
        _environment = environment;
        _shown = shown;
        _post = post;
        _log = log;
    }

    /// <summary>The setup for the Windows user's own environment variables.</summary>
    /// <inheritdoc cref="TelemetrySetup(Func{GameInstall?}, IUserEnvironment, Func{bool}, Action{Action}, AppLog)"/>
    public static TelemetrySetup ForTheUser(Func<GameInstall?> install, Func<bool> shown, Action<Action> post, AppLog log) =>
        new(install, new WindowsUserEnvironment(), shown, post, log);

    /// <summary>Raised on the dispatcher after each check, answer, and start and end of an adding.</summary>
    public event Action? Changed;

    /// <summary>The last check; null when no folder was known then, or none ran.</summary>
    public SetupCheck? Last { get; private set; }

    /// <summary>Whether the service has answered since the game started; false while it does not run.</summary>
    public bool HasAnswered { get; private set; }

    /// <summary>Whether something was added since the game last started, which the game reads only at its start.</summary>
    public bool RestartNeeded { get; private set; }

    public bool IsAdding { get; private set; }

    /// <summary>Why the last adding failed; null when it did not.</summary>
    public string? AddError { get; private set; }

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
        }

        if (!running)
        {
            HasAnswered = false;
        }

        _running = running;
        if (_shown())
        {
            Check();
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
        Changed?.Invoke();
    }

    /// <summary>Adds what is missing, off the dispatcher, then checks again; nothing while it adds already.</summary>
    public void Add()
    {
        if (IsAdding || _install() is not { } install)
        {
            return;
        }

        IsAdding = true;
        AddError = null;
        Changed?.Invoke();
        _ = AddAsync(install);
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
    /// then sets the variable when it is not set. True when it added anything.
    /// </summary>
    internal static bool AddTo(GameInstall install, IUserEnvironment environment, AppLog log)
    {
        var path = UserConfig.PathOf(install);
        var (text, encoding) = ReadText(path) ?? (string.Empty, Utf8);
        var missing = MissingLinesIn(text);
        if (missing.Count > 0)
        {
            using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            file.Write(encoding.GetBytes(Addition(text, missing)));
            log.Info($"Telemetry's setup added {missing.Count} lines to the {install.Channel} user.cfg");
        }

        var variableMissing = !IsVariableSet(environment.Get(VariableName));
        if (variableMissing)
        {
            environment.Set(VariableName, VariableValue);
            log.Info($"Telemetry's setup set {VariableName} for the user");
        }

        return missing.Count > 0 || variableMissing;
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
    /// adding. An exception is logged by its type (DATA-6) and shown as the error; nothing awaits this task.
    /// </summary>
    private async Task AddAsync(GameInstall install)
    {
        var added = false;
        string? error = null;
        try
        {
            added = await Task.Run(() => AddTo(install, _environment, _log));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            error = e.Message;
            _log.Warning($"Telemetry's setup could not add what is missing: {AppLog.Describe(e)}");
        }
        catch (Exception e)
        {
            error = e.Message;
            _log.Error("Telemetry's setup failed to add what is missing", e);
        }
        finally
        {
            _post(() =>
            {
                IsAdding = false;
                AddError = error;
                RestartNeeded |= added;
                Check();
            });
        }
    }
}
