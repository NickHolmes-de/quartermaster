using System.CommandLine.Invocation;
using Mags.App;
using Mags.Logging;

namespace Mags.Tests.App;

public sealed class AppEventsTests : IDisposable
{
    private readonly string _show = $@"Local\Mags.Tests.Show.{Guid.NewGuid():N}";
    private readonly string _quit = $@"Local\Mags.Tests.Quit.{Guid.NewGuid():N}";
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeCommands _commands = new();

    public AppEventsTests() => _log = new AppLog(_logText, TimeProvider.System, profile: null);

    public void Dispose() => _logText.Dispose();

    [Fact]
    public void AskToShow_TheAppWaiting_SetsShow()
    {
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, _show);

        Assert.True(AppEvents.AskToShow(_show));

        Assert.True(show.WaitOne(0));
    }

    [Fact]
    public void AskToShow_NoAppWaiting_SetsNothing() => Assert.False(AppEvents.AskToShow(_show));

    [Fact]
    public void AskToShow_TheNameTakenByAMutex_SetsNothing()
    {
        using var mutex = new Mutex(false, _show);

        Assert.False(AppEvents.AskToShow(_show));
    }

    [Fact]
    public void CommandLine_NoArguments_IsTheOnlyStartThatReachesTheBackgroundApp()
    {
        var root = AppCommands.Create();

        // The root's action starts the background app, whose second start sets Show.
        var none = root.Parse([]);
        Assert.Same(root, none.CommandResult.Command);
        Assert.IsNotType<ParseErrorAction>(none.Action);
    }

    [Theory]
    [InlineData("report")]
    [InlineData("report", "--keep-open")]
    [InlineData("--veloapp-install", "0.4.0")]
    public void CommandLine_WithArguments_NeverReachesTheBackgroundApp(params string[] args)
    {
        var root = AppCommands.Create();

        var parse = root.Parse(args);

        Assert.True(parse.CommandResult.Command != root || parse.Action is ParseErrorAction);
    }

    [Fact]
    public async Task Listen_ShowAndQuitSet_CallTheTraysCommands()
    {
        using var events = AppEvents.Create(_show, _quit);
        events.Listen(_commands.OpenSettings, _commands.Quit, _log);

        Assert.True(AppEvents.AskToShow(_show));
        await Eventually(() => _commands.Settings == 1);
        using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, _quit))
        {
            quit.Set();
        }

        await Eventually(() => _commands.Quits == 1);
        Assert.Equal(1, _commands.Settings);
        Assert.DoesNotContain("named event", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Listen_ShowSetBeforeIt_OpensTheSettingsOnce()
    {
        using var events = AppEvents.Create(_show, _quit);
        Assert.True(AppEvents.AskToShow(_show));

        events.Listen(_commands.OpenSettings, _commands.Quit, _log);

        await Eventually(() => _commands.Settings == 1);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(1, _commands.Settings);
    }

    [Fact]
    public async Task Listen_AnEventMadeFirstByAnotherProcess_LeavesItUnusedAndLogsIt()
    {
        using var foreign = new EventWaitHandle(false, EventResetMode.AutoReset, _quit);

        using var events = AppEvents.Create(_show, _quit);
        events.Listen(_commands.OpenSettings, _commands.Quit, _log);
        foreign.Set();
        Assert.True(AppEvents.AskToShow(_show));
        await Eventually(() => _commands.Settings == 1);

        Assert.Equal(0, _commands.Quits);
        // Nothing waited on it, so the set is still there.
        Assert.True(foreign.WaitOne(0));
        var log = _logText.ToString();
        Assert.Contains("The named event Quit was made by another process first, so the app runs without it", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Show was made", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Listen_ANameTakenByAnotherKindOfObject_RunsWithoutItAndLogsIt()
    {
        using var mutex = new Mutex(false, _show);

        using var events = AppEvents.Create(_show, _quit);
        events.Listen(_commands.OpenSettings, _commands.Quit, _log);

        Assert.Contains("The named event Show was made by another process first, so the app runs without it", _logText.ToString(), StringComparison.Ordinal);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "The condition was not met in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private sealed class FakeCommands
    {
        private int _settings;
        private int _quits;

        public int Settings => Volatile.Read(ref _settings);

        public int Quits => Volatile.Read(ref _quits);

        public void OpenSettings() => Interlocked.Increment(ref _settings);

        public void Quit() => Interlocked.Increment(ref _quits);
    }
}
