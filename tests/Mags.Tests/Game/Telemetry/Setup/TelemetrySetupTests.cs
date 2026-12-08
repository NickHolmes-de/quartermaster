using System.Text;
using Mags.Game;
using Mags.Game.Telemetry;
using Mags.Game.Telemetry.Setup;
using Mags.Logging;

namespace Mags.Tests.Game.Telemetry.Setup;

public sealed class TelemetrySetupTests : IDisposable
{
    private const string AllLines = """
        grpc.client.server.enabled = 1
        grpc.client.server.port = 50051
        server.game.telemetry.enabled = 1
        server.game.telemetry.trigger.actions.enabled = 1
        """;

    private readonly string _root = Directory.CreateTempSubdirectory("telemetry-setup-").FullName;
    private readonly GameInstall _install;
    private readonly FakeUserEnvironment _environment = new();
    private readonly AppLog _log = new(new StringWriter(), TimeProvider.System, profile: null);
    private readonly Queue<Action> _posted = new();
    private readonly List<Wait> _delays = [];
    private GameInstall? _current;
    private bool _shown = true;

    public TelemetrySetupTests()
    {
        var folder = Path.Combine(_root, "LIVE");
        Directory.CreateDirectory(folder);
        _install = new GameInstall(folder, "LIVE");
        _current = _install;
    }

    private string UserCfg => UserConfig.PathOf(_install);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void MissingLines_None_IsEveryLine()
    {
        Assert.Equal(TelemetrySetup.Lines, TelemetrySetup.MissingLines([]));
    }

    [Fact]
    public void MissingLines_EveryLineAmongOthers_IsNone()
    {
        string[] lines = ["r_displayInfo = 0", .. AllLines.Split('\n'), "sys_maxFPS = 144"];

        Assert.Empty(TelemetrySetup.MissingLines(lines));
    }

    [Theory]
    [InlineData("; grpc.client.server.enabled = 1")]
    [InlineData("-- grpc.client.server.enabled = 1")]
    [InlineData("# grpc.client.server.enabled = 1")]
    [InlineData("grpc.client.server.enabled = 0")]
    [InlineData("grpc.client.server.enabled")]
    public void MissingLines_ACommentOrAnotherValue_IsMissing(string line)
    {
        Assert.Equal([TelemetrySetup.Lines[0]], TelemetrySetup.MissingLines([line, .. AllLines.Split('\n').Skip(1)]));
    }

    [Theory]
    [InlineData("GRPC.Client.Server.Enabled=1")]
    [InlineData("  grpc.client.server.enabled = 1 ; on")]
    [InlineData("grpc.client.server.enabled = 1\r")]
    public void MissingLines_AnotherCaseSpacingOrLineEnd_IsInEffect(string line)
    {
        Assert.Empty(TelemetrySetup.MissingLines([line, .. AllLines.Split('\n').Skip(1)]));
    }

    [Fact]
    public void MissingLines_TheLastLineOfASettingWins()
    {
        Assert.Empty(TelemetrySetup.MissingLines(["grpc.client.server.enabled = 0", .. AllLines.Split('\n')]));
        Assert.Equal([TelemetrySetup.Lines[0]], TelemetrySetup.MissingLines([.. AllLines.Split('\n'), "grpc.client.server.enabled = 0"]));
    }

    [Fact]
    public void MissingLines_AnyValidPort_IsInEffect()
    {
        var others = AllLines.Split('\n').Where(line => !line.StartsWith(TelemetryPorts.PortSetting, StringComparison.Ordinal)).ToArray();

        Assert.Empty(TelemetrySetup.MissingLines([.. others, "grpc.client.server.port = 2942"]));
        Assert.Equal([TelemetrySetup.Lines[1]], TelemetrySetup.MissingLines([.. others, "grpc.client.server.port = 0"]));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("false", false)]
    [InlineData("1", false)]
    [InlineData(null, false)]
    public void IsVariableSet_IsTrueOnlyForTrue(string? value, bool set)
    {
        Assert.Equal(set, TelemetrySetup.IsVariableSet(value));
    }

    [Fact]
    public void Addition_ToNothing_IsEachLineWithCrlf()
    {
        Assert.Equal("a = 1\r\nb = 2\r\n", TelemetrySetup.Addition(string.Empty, [new("a", "1"), new("b", "2")]));
    }

    [Fact]
    public void Addition_ToAFileOfLf_TakesItsLineEnds()
    {
        Assert.Equal("a = 1\n", TelemetrySetup.Addition("x = 0\n", [new("a", "1")]));
    }

    [Fact]
    public void Addition_ToAFileWithNoLastLineEnd_StartsOnANewLine()
    {
        Assert.Equal("\r\na = 1\r\n", TelemetrySetup.Addition("x = 0\r\ny = 1", [new("a", "1")]));
    }

    [Fact]
    public void Addition_OfNothing_IsEmpty()
    {
        Assert.Equal(string.Empty, TelemetrySetup.Addition("x = 0", []));
    }

    [Fact]
    public void AddTo_NoUserConfig_CreatesItWithEveryLineAndSetsTheVariable()
    {
        var added = new TelemetrySetup.Added();

        TelemetrySetup.AddTo(_install, _environment, _log, added);

        Assert.Equal(4, added.Lines);
        Assert.True(added.Variable);
        Assert.Equal(AllLines.ReplaceLineEndings("\r\n") + "\r\n", File.ReadAllText(UserCfg));
        Assert.Equal("true", _environment.Get(TelemetrySetup.VariableName));
        Assert.True(TelemetrySetup.Read(_install, _environment).IsOn);
    }

    [Fact]
    public void AddTo_AUserConfigWithOtherLinesAndComments_KeepsEveryByteAndAddsOnlyWhatIsMissing()
    {
        var before = "; my settings\r\nr_displayInfo = 0\r\n-- grpc.client.server.enabled = 1\r\nserver.game.telemetry.enabled = 1\r\nsys_maxFPS = 144";
        var bytes = Encoding.ASCII.GetBytes(before);
        File.WriteAllBytes(UserCfg, bytes);

        TelemetrySetup.AddTo(_install, _environment, _log, new TelemetrySetup.Added());

        var after = File.ReadAllBytes(UserCfg);
        Assert.Equal(bytes, after[..bytes.Length]);
        Assert.Equal(
            "\r\ngrpc.client.server.enabled = 1\r\ngrpc.client.server.port = 50051\r\nserver.game.telemetry.trigger.actions.enabled = 1\r\n",
            Encoding.ASCII.GetString(after[bytes.Length..]));
        Assert.True(TelemetrySetup.Read(_install, _environment).IsOn);
    }

    [Fact]
    public void AddTo_AUserConfigWithAByteOrderMark_KeepsItAndItsEncoding()
    {
        File.WriteAllText(UserCfg, "r_displayInfo = 0\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var bytes = File.ReadAllBytes(UserCfg);

        TelemetrySetup.AddTo(_install, _environment, _log, new TelemetrySetup.Added());

        var after = File.ReadAllBytes(UserCfg);
        Assert.Equal(bytes, after[..bytes.Length]);
        Assert.True(after.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.True(TelemetrySetup.Read(_install, _environment).IsOn);
    }

    [Fact]
    public void AddTo_AUserConfigInUtf16_AddsInUtf16()
    {
        File.WriteAllText(UserCfg, "r_displayInfo = 0\r\n", Encoding.Unicode);

        TelemetrySetup.AddTo(_install, _environment, _log, new TelemetrySetup.Added());

        Assert.Equal("r_displayInfo = 0\r\n" + AllLines.ReplaceLineEndings("\r\n") + "\r\n", File.ReadAllText(UserCfg, Encoding.Unicode));
    }

    [Fact]
    public void AddTo_NothingMissing_ChangesNothing()
    {
        File.WriteAllText(UserCfg, AllLines);
        _environment.Set(TelemetrySetup.VariableName, "true");
        _environment.Sets = 0;

        var added = new TelemetrySetup.Added();

        TelemetrySetup.AddTo(_install, _environment, _log, added);

        Assert.False(added.Any);
        Assert.Equal(AllLines, File.ReadAllText(UserCfg));
        Assert.Equal(0, _environment.Sets);
    }

    [Fact]
    public void Read_NoChannelFolder_IsEveryLineMissingWithNoError()
    {
        var check = TelemetrySetup.Read(new GameInstall(Path.Combine(_root, "PTU"), "PTU"), _environment);

        Assert.Equal(TelemetrySetup.Lines, check.Missing);
        Assert.True(check.VariableMissing);
        Assert.Null(check.Error);
    }

    [Fact]
    public void State_NoFolder_IsUnknown()
    {
        _current = null;
        var setup = Setup();

        setup.Check();

        Assert.Equal(TelemetryStatus.Unknown, setup.State);
    }

    [Fact]
    public void State_FollowsTheCheck()
    {
        var setup = Setup();
        setup.Check();
        Assert.Equal(TelemetryStatus.Off, setup.State);

        File.WriteAllText(UserCfg, AllLines);
        _environment.Set(TelemetrySetup.VariableName, "true");
        setup.Check();
        Assert.Equal(TelemetryStatus.On, setup.State);
    }

    [Fact]
    public void Answered_WhileTheGameRuns_IsAnsweringUntilItStops()
    {
        var setup = Setup();
        setup.Answered();
        Assert.False(setup.HasAnswered);

        setup.GameChanged(running: true);
        setup.Answered();
        Assert.Equal(TelemetryStatus.Answering, setup.State);

        setup.GameChanged(running: false);
        Assert.Equal(TelemetryStatus.Off, setup.State);
    }

    [Fact]
    public void GameChanged_WhileNothingShowsIt_DoesNotCheck()
    {
        _shown = false;
        var setup = Setup();

        setup.GameChanged(running: true);

        Assert.Null(setup.Last);
    }

    [Fact]
    public async Task Add_AddsOffTheDispatcherThenChecksAndAsksForARestartUntilTheGameStarts()
    {
        var setup = Setup();
        var changes = 0;
        setup.Changed += () => changes++;

        var adding = setup.Add();
        Assert.True(setup.IsAdding);
        Assert.Same(adding, setup.Add());
        Assert.False(adding.IsCompleted);
        await RunPostedAsync();

        Assert.Equal(new AddResult(4, Variable: true, Failure: null), await adding);
        Assert.False(setup.IsAdding);
        Assert.Null(setup.AddError);
        Assert.True(setup.RestartNeeded);
        Assert.True(setup.SaysRestart);
        Assert.Equal(TelemetryStatus.On, setup.State);
        Assert.Equal(2, changes);

        setup.GameChanged(running: true);
        Assert.False(setup.RestartNeeded);
        Assert.False(setup.SaysRestart);
    }

    [Fact]
    public async Task Add_NothingMissing_AsksForNoRestart()
    {
        File.WriteAllText(UserCfg, AllLines);
        _environment.Set(TelemetrySetup.VariableName, "true");
        var setup = Setup();

        var adding = setup.Add();
        await RunPostedAsync();

        Assert.Equal(new AddResult(0, Variable: false, Failure: null), await adding);
        Assert.False(setup.SaysRestart);
    }

    [Fact]
    public async Task Add_NoFolder_FailsWithoutAdding()
    {
        _current = null;
        var setup = Setup();

        var result = await setup.Add();

        Assert.Equal(AddFailure.Failed, result.Failure);
        Assert.False(setup.IsAdding);
    }

    [Fact]
    public async Task Add_ThatFails_SaysWhy()
    {
        Directory.Delete(_install.Folder);
        var setup = Setup();

        var adding = setup.Add();
        await RunPostedAsync();

        Assert.Equal(AddFailure.NotWritten, (await adding).Failure);
        Assert.Equal(AddFailure.NotWritten, setup.AddError);
        Assert.False(setup.RestartNeeded);
        Assert.Equal(TelemetryStatus.Off, setup.State);
    }

    [Fact]
    public async Task Add_ThatThrowsUnexpectedly_ComesBackFromAddingAndSaysWhy()
    {
        _environment.SetThrows = new ArgumentException("Unexpected.");
        var setup = Setup();

        var adding = setup.Add();
        await RunPostedAsync();

        Assert.False(setup.IsAdding);
        Assert.Equal(AddFailure.Failed, setup.AddError);
        Assert.Equal(new AddResult(4, Variable: false, AddFailure.Failed), await adding);

        _environment.SetThrows = null;
        adding = setup.Add();
        Assert.True(setup.IsAdding);
        await RunPostedAsync();
        await adding;
        Assert.False(setup.IsAdding);
    }

    [Fact]
    public async Task JoinedServer_AfterAnAddingAndNoAnswerInTheWait_SaysRestartAgain()
    {
        var setup = await AddedAsync();

        setup.GameChanged(running: true);
        Assert.Empty(_delays);
        setup.JoinedServer();
        Assert.False(setup.SaysRestart);
        var wait = Assert.Single(_delays);
        Assert.Equal(TelemetrySetup.AnswerWait, wait.Delay);

        wait.Ended.SetResult();
        await RunPostedAsync();

        Assert.True(setup.RestartAgain);
        Assert.True(setup.SaysRestart);

        setup.Answered();
        Assert.False(setup.SaysRestart);
    }

    [Fact]
    public async Task JoinedServer_AnswerWithinTheWait_NeverSaysRestartAgain()
    {
        var setup = await AddedAsync();
        setup.GameChanged(running: true);
        setup.JoinedServer();

        setup.Answered();
        var wait = Assert.Single(_delays);
        Assert.True(wait.Token.IsCancellationRequested);

        setup.GameChanged(running: false);
        setup.GameChanged(running: true);
        setup.JoinedServer();
        Assert.Single(_delays);
        Assert.False(setup.SaysRestart);
    }

    [Fact]
    public async Task JoinedServer_StopWithinTheWait_WatchesTheNextRunsJoinAgain()
    {
        var setup = await AddedAsync();
        setup.GameChanged(running: true);
        setup.JoinedServer();

        setup.GameChanged(running: false);
        Assert.True(_delays[0].Token.IsCancellationRequested);

        setup.GameChanged(running: true);
        Assert.Single(_delays);
        setup.JoinedServer();
        Assert.Equal(2, _delays.Count);
        Assert.False(setup.SaysRestart);
    }

    [Fact]
    public async Task JoinedServer_ALaterJoinOfTheRun_LeavesTheWaitRunning()
    {
        var setup = await AddedAsync();
        setup.GameChanged(running: true);
        setup.JoinedServer();

        setup.JoinedServer();

        var wait = Assert.Single(_delays);
        Assert.False(wait.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task JoinedServer_WhileTheGameIsNotRunning_IsNotWatched()
    {
        var setup = await AddedAsync();

        setup.JoinedServer();

        Assert.Empty(_delays);
    }

    [Fact]
    public async Task JoinedServer_AfterTheServiceAnswered_IsNotWatched()
    {
        var setup = await AddedAsync();
        setup.GameChanged(running: true);
        setup.Answered();

        setup.JoinedServer();

        Assert.Empty(_delays);
    }

    [Fact]
    public void JoinedServer_WithNothingAdded_IsNotWatched()
    {
        var setup = Setup();
        setup.GameChanged(running: true);

        setup.JoinedServer();

        Assert.Empty(_delays);
    }

    private TelemetrySetup Setup() => new(() => _current, _environment, () => _shown, Post, DelayAsync, _log);

    /// <summary>A setup that has added every line and the variable, its result taken.</summary>
    private async Task<TelemetrySetup> AddedAsync()
    {
        var setup = Setup();
        var adding = setup.Add();
        await RunPostedAsync();
        await adding;
        return setup;
    }

    /// <summary>A wait that ends only when the test ends it, or is cancelled.</summary>
    private Task DelayAsync(TimeSpan delay, CancellationToken token)
    {
        var wait = new Wait(delay, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), token);
        token.Register(() => wait.Ended.TrySetCanceled(token));
        _delays.Add(wait);
        return wait.Ended.Task;
    }

    private sealed record Wait(TimeSpan Delay, TaskCompletionSource Ended, CancellationToken Token);

    private void Post(Action action)
    {
        lock (_posted)
        {
            _posted.Enqueue(action);
        }
    }

    /// <summary>Waits for the adding to post its result, and runs it as the dispatcher would.</summary>
    private async Task RunPostedAsync()
    {
        for (var i = 0; i < 500; i++)
        {
            lock (_posted)
            {
                if (_posted.TryDequeue(out var action))
                {
                    action();
                    return;
                }
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail("Nothing was posted.");
    }
}

/// <summary>The user's variables, in memory.</summary>
internal sealed class FakeUserEnvironment : IUserEnvironment
{
    private readonly Dictionary<string, string> _variables = new(StringComparer.OrdinalIgnoreCase);

    public int Sets { get; set; }

    /// <summary>Thrown from <see cref="Set"/> when given, as an unexpected failure of the write.</summary>
    public Exception? SetThrows { get; set; }

    public string? Get(string name) => _variables.GetValueOrDefault(name);

    public void Set(string name, string value)
    {
        if (SetThrows is { } exception)
        {
            throw exception;
        }

        Sets++;
        _variables[name] = value;
    }
}
