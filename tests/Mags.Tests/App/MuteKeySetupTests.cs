using System.Collections.Concurrent;
using Mags.App;
using Mags.App.Actions;
using Mags.Game.Bindings;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;
using Mags.Tests.Game.Bindings;
using Mags.Tests.Voice;
using Mags.Voice.Buttons;

namespace Mags.Tests.App;

public sealed class MuteKeySetupTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly ScanCode F13 = GameKeys.Of("f13")!.Value;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly FakeGameKeyboard _keyboard = new();
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly SemaphoreSlim _postedCount = new(0);
    private readonly List<AppMessage> _sent = [];
    private readonly List<TimeSpan> _waits = [];
    private readonly TaskCompletionSource _waited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _waiting = new(0);
    private readonly ActionRunner _runner;
    private readonly MuteKeySetup _setup;
    private readonly ActionBindings _bindings;
    private readonly SettingsChatMute _mute;

    public MuteKeySetupTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        _bindings = Bind(("v_flightready", "kb1_f14"));
        _runner = new ActionRunner(Post, _sent.Add, new TimerTime(), _log);
        _mute = new SettingsChatMute(_keyboard, () => _bindings);
        _mute.Use("f13");
        _setup = new MuteKeySetup(_store, () => _bindings, _mute, _runner, WaitAsync, _sent.Add, _log);
    }

    public void Dispose()
    {
        _runner.Dispose();
        _log.Dispose();
        _logText.Dispose();
        _postedCount.Dispose();
        _waiting.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void SendKeys_ListsF13ToF24WithWhatMakesEachUnusable()
    {
        var f15 = GameKeys.Of("f15")!.Value;
        _setup.SendKeys(new Settings { PrivateButton = PushToTalkButton.Key(f15.Code, f15.IsExtended) });

        var keys = Assert.IsType<AppMessage.MuteKeys>(Assert.Single(_sent));
        Assert.Equal("f13", keys.Current);
        Assert.Equal(["f13", "f14", "f15", "f16", "f17", "f18", "f19", "f20", "f21", "f22", "f23", "f24"], keys.Keys.Select(k => k.Key));
        Assert.Equal(new MuteKeyOption("f13", null, null, null), keys.Keys[0]);
        Assert.Equal(MuteKeyRefusal.BoundInGame, keys.Keys[1].Refusal);
        Assert.False(string.IsNullOrEmpty(keys.Keys[1].BoundTo));
        Assert.Equal(new MuteKeyOption("f15", MuteKeyRefusal.PushToTalkButton, null, ButtonMode.Private), keys.Keys[2]);
    }

    [Fact]
    public void SendKeys_NothingNew_IsNotSentAgainUntilAWindowConnects()
    {
        _setup.SendKeys(new Settings());
        _setup.SendKeys(new Settings());
        Assert.Single(_sent);

        _setup.Connected();
        _setup.SendKeys(new Settings());

        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public void Set_AFreeKey_KeepsIt()
    {
        var changed = _setup.Set("f16", new Settings());

        Assert.Equal("f16", changed?.MuteKey);
        Assert.Equal("f16", _store.Load().MuteKey);
        Assert.Equal("f16", Assert.IsType<AppMessage.MuteKeys>(Assert.Single(_sent)).Current);
    }

    [Theory]
    [InlineData("f14")]
    [InlineData("f1")]
    public void Set_AKeyBoundInTheGameOrNotOffered_IsRefusedAndTheListSent(string key)
    {
        Assert.Null(_setup.Set(key, new Settings()));

        Assert.Equal("f13", _store.Load().MuteKey);
        Assert.Equal("f13", Assert.IsType<AppMessage.MuteKeys>(Assert.Single(_sent)).Current);
        Assert.Contains("The mute key picked was not kept", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_Send_WaitsThenSendsTheKeyDownAndUp()
    {
        _setup.Start(ActionKind.SendMuteKey, new Settings());
        await WaitingAsync();
        Assert.Empty(_keyboard.Sent);
        _waited.SetResult();

        Assert.Equal(ActionOutcome.Done, (await EndAsync()).Outcome);
        Assert.Equal([TimeSpan.FromSeconds(5)], _waits);
        Assert.Equal([InputStep.KeyDown(F13), InputStep.KeyUp(F13)], _keyboard.Sent);
    }

    [Fact]
    public async Task Start_SendCancelled_SendsNothing()
    {
        _setup.Start(ActionKind.SendMuteKey, new Settings());
        await WaitingAsync();
        _runner.Cancel(Started().Id);

        Assert.Equal(ActionOutcome.Cancelled, (await EndAsync()).Outcome);
        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public async Task Start_Test_HoldsTheKeyAndACancelLetsItUp()
    {
        _setup.Start(ActionKind.TestMuteKey, new Settings());
        await WaitingAsync();
        Assert.Equal([InputStep.KeyDown(F13)], _keyboard.Sent);
        _runner.Cancel(Started().Id);

        Assert.Equal(ActionOutcome.Cancelled, (await EndAsync()).Outcome);
        Assert.Equal([InputStep.KeyDown(F13), InputStep.KeyUp(F13)], _keyboard.Sent);
    }

    [Fact]
    public async Task Start_Test_EndingDuringAPrivatePress_LeavesTheKeyDownUntilThePressEnds()
    {
        _setup.Start(ActionKind.TestMuteKey, new Settings());
        await WaitingAsync();
        Assert.Equal(ChatMuteOutcome.Sent, _mute.Down());
        _waited.SetResult();

        Assert.Equal(ActionOutcome.Done, (await EndAsync()).Outcome);
        Assert.Equal([InputStep.KeyDown(F13)], _keyboard.Sent);
        _mute.Up();
        Assert.Equal([InputStep.KeyDown(F13), InputStep.KeyUp(F13)], _keyboard.Sent);
    }

    [Fact]
    public void Start_AKeyUnusable_IsRefusedAfterTheListAndASetRefusedSendsTheListAgain()
    {
        _setup.SendKeys(new Settings { MuteKey = "f14" });
        _sent.Clear();
        _setup.Start(ActionKind.SendMuteKey, new Settings { MuteKey = "f14" });
        Assert.Equal([new AppMessage.ActionRefused(ActionKind.SendMuteKey, ActionRefusal.MuteKeyUnusable)], _sent);

        // Nothing new in the list, so only the refusal; a refusal to set a key sends the list again all the same.
        _sent.Clear();
        Assert.Null(_setup.Set("f1", new Settings { MuteKey = "f14" }));
        Assert.IsType<AppMessage.MuteKeys>(Assert.Single(_sent));
    }

    [Fact]
    public async Task Start_Test_ToItsEnd_LetsTheKeyUp()
    {
        _setup.Start(ActionKind.TestMuteKey, new Settings());
        await WaitingAsync();
        _waited.SetResult();

        Assert.Equal(ActionOutcome.Done, (await EndAsync()).Outcome);
        Assert.Equal([InputStep.KeyDown(F13), InputStep.KeyUp(F13)], _keyboard.Sent);
    }

    [Fact]
    public async Task Start_WindowsRefusesTheKey_EndsSendRefused()
    {
        _keyboard.Refuse = true;
        _setup.Start(ActionKind.TestMuteKey, new Settings());

        Assert.Equal(ActionOutcome.SendRefused, (await EndAsync()).Outcome);
        Assert.Empty(_waits);
    }

    [Theory]
    [InlineData(ActionKind.SendMuteKey)]
    [InlineData(ActionKind.TestMuteKey)]
    public void Start_AKeyBoundInTheGame_IsRefusedAndSendsNothing(ActionKind kind)
    {
        _setup.Start(kind, new Settings { MuteKey = "f14" });

        Assert.Equal(new AppMessage.ActionRefused(kind, ActionRefusal.MuteKeyUnusable), _sent[^1]);
        Assert.False(_runner.IsRunning);
        Assert.Empty(_keyboard.Sent);
    }

    private async Task WaitAsync(TimeSpan time, CancellationToken token)
    {
        lock (_waits)
        {
            _waits.Add(time);
        }

        _waiting.Release();
        await _waited.Task.WaitAsync(token);
    }

    private async Task WaitingAsync() => Assert.True(await _waiting.WaitAsync(Wait, TestContext.Current.CancellationToken), "The action never waited");

    private AppMessage.ActionStarted Started() => _sent.OfType<AppMessage.ActionStarted>().Single();

    /// <summary>Runs what is posted to the dispatcher until the action's end is sent.</summary>
    private async Task<AppMessage.ActionEnded> EndAsync()
    {
        while (true)
        {
            if (_sent.OfType<AppMessage.ActionEnded>().FirstOrDefault() is { } ended)
            {
                return ended;
            }

            Assert.True(await _postedCount.WaitAsync(Wait, TestContext.Current.CancellationToken), "The action never ended");
            Assert.True(_posted.TryDequeue(out var item));
            item();
        }
    }

    private void Post(Action item)
    {
        _posted.Enqueue(item);
        _postedCount.Release();
    }

    private ActionBindings Bind(params (string Action, string Input)[] rebinds)
    {
        var player = new Dictionary<ActionId, PlayerRebind>();
        foreach (var (action, input) in rebinds)
        {
            var map = BindingSamples.Defaults.Single(d => d.Name == action).ActionMap;
            player[new ActionId(map, action)] = new PlayerRebind(input, string.Empty);
        }

        return ActionBindings.Merge(BindingSamples.Defaults, player, _log);
    }
}
