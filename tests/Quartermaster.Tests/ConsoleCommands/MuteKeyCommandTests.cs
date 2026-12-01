using Quartermaster.App;
using Quartermaster.ConsoleCommands;
using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Tests.Game.Bindings;
using Quartermaster.Tests.Voice;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class MuteKeyCommandTests : IDisposable
{
    private static readonly PushToTalkButtons NoButtons = new(null, null);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly StringWriter _output = new();
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly FakeGameKeyboard _keyboard = new();
    private readonly List<string> _events = [];
    private ActionBindings _bindings;

    public MuteKeyCommandTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        _bindings = Bind();
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
        _output.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task Check_AFreeKey_SaysSoAndChangesNothing()
    {
        Assert.Equal(0, await Run(send: false, test: false));

        Assert.Contains("F13 is the voice chat's mute key, and nothing in the game is bound to it.", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal("f13", _store.Load().MuteKey);
        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public async Task Check_ABoundKey_NamesTheActionAndKeepsTheNextFreeOne()
    {
        _bindings = Bind(("v_toggle_landing_system", "kb1_f13"), ("v_flightready", "kb1_f14"));

        Assert.Equal(0, await Run(send: false, test: false, input: "\n"));

        var output = _output.ToString();
        Assert.Contains("F13 is bound in the game to Landing System (Toggle).", output, StringComparison.Ordinal);
        Assert.Contains("Use F15, which nothing in the game is bound to?", output, StringComparison.Ordinal);
        Assert.Equal("f15", _store.Load().MuteKey);
        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public async Task Check_ABoundKeyAndTheOfferRefused_KeepsTheKey()
    {
        _bindings = Bind(("v_toggle_landing_system", "kb1_f13"));

        Assert.Equal(1, await Run(send: false, test: false, input: "n\n"));
        Assert.Equal(1, await Run(send: false, test: false, input: string.Empty));

        Assert.Equal("f13", _store.Load().MuteKey);
    }

    [Fact]
    public void NextFree_GoesRoundFromTheKeyAfter()
    {
        _bindings = Bind(("v_toggle_landing_system", "kb1_f13"), ("v_flightready", "kb1_f24"));

        Assert.Equal("f14", MuteKeyCommand.NextFree(_bindings, NoButtons, "f24"));
        Assert.Equal("f14", MuteKeyCommand.NextFree(_bindings, NoButtons, "f13"));
        Assert.Equal("f22", MuteKeyCommand.NextFree(_bindings, NoButtons, "f21"));
        Assert.Equal("f14", MuteKeyCommand.NextFree(_bindings, NoButtons, "f99"));
    }

    /// <summary>The pick refuses the mute key; the other way round, a mute key can't be a picked push-to-talk button (#227).</summary>
    [Fact]
    public async Task Check_AKeyThatIsAPushToTalkButton_NamesItAndKeepsTheNextKeyNoButtonHolds()
    {
        var f13 = GameKeys.Of("f13")!.Value;
        var f14 = GameKeys.Of("f14")!.Value;
        _store.Save(new Settings { PrivateButton = PushToTalkButton.Key(f13.Code, f13.IsExtended), SharedButton = PushToTalkButton.Key(f14.Code, f14.IsExtended) });

        Assert.Equal(0, await Run(send: false, test: false, input: "\n"));

        var output = _output.ToString();
        Assert.Contains("F13 is the private push-to-talk button.", output, StringComparison.Ordinal);
        Assert.Contains("Use F15, which nothing in the game is bound to?", output, StringComparison.Ordinal);
        Assert.Equal("f15", _store.Load().MuteKey);
    }

    [Fact]
    public async Task Send_AKeyThatIsAPushToTalkButton_SendsNothing()
    {
        var f13 = GameKeys.Of("f13")!.Value;
        _store.Save(new Settings { SharedButton = PushToTalkButton.Key(f13.Code, f13.IsExtended) });

        Assert.Equal(1, await Run(send: true, test: false));

        Assert.Empty(_keyboard.Sent);
        Assert.Contains("F13 is the shared push-to-talk button. So it is not sent", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Keys_AreF13ToF24_AndEachHasAScanCode()
    {
        Assert.Equal(12, MuteKeyCommand.Keys.Count);
        Assert.Equal(("f13", "f24"), (MuteKeyCommand.Keys[0], MuteKeyCommand.Keys[^1]));
        Assert.All(MuteKeyCommand.Keys, key => Assert.NotNull(GameKeys.Of(key)));
        Assert.Equal((ushort)0x6E, GameKeys.Of("f23")?.Code);
        Assert.Equal((ushort)0x76, GameKeys.Of("f24")?.Code);
    }

    [Fact]
    public async Task Send_WaitsFiveSecondsThenSendsTheKeyOnce()
    {
        _store.Save(new Settings { MuteKey = "f17" });

        Assert.Equal(0, await Run(send: true, test: false));

        Assert.Equal(["wait 5", "f17 down", "f17 up"], Events());
    }

    [Fact]
    public async Task Test_HoldsTheKeyForFiveSeconds()
    {
        Assert.Equal(0, await Run(send: false, test: true));

        Assert.Equal(["f13 down", "wait 5", "f13 up"], Events());
    }

    [Fact]
    public async Task Send_ABoundKey_SendsNothing()
    {
        _bindings = Bind(("v_toggle_landing_system", "kb1_f13"));

        Assert.Equal(1, await Run(send: true, test: true));

        Assert.Empty(_keyboard.Sent);
        Assert.Contains("So it is not sent", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_WindowsRefusing_SaysWhy()
    {
        _keyboard.Refuse = true;

        Assert.Equal(1, await Run(send: true, test: false));

        Assert.Contains("Windows refused to send F13", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Test_StoppedByCtrlC_LetsTheKeyUpAndExits1()
    {
        // Ctrl+C cancels the wait while the key is held, as CtrlC does to the command's token.
        Assert.Equal(1, await Run(send: false, test: true, stopped: true));

        Assert.Equal(["f13 down", "wait 5", "f13 up"], Events());
        Assert.Contains("Stopped: F13 is up again.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_StoppedByCtrlC_SendsNothing()
    {
        Assert.Equal(1, await Run(send: true, test: false, stopped: true));

        Assert.Equal(["wait 5"], Events());
        Assert.Contains("Stopped: F13 was not sent.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ActionName_TextFromTheGame_IsCleaned()
    {
        var bound = _bindings.Find("spaceship_movement", "v_toggle_landing_system")!;
        var named = bound with { Action = bound.Action with { DisplayName = "Landing\u001b]52;c;AAAA\u0007 Gear" } };

        Assert.Equal("Landing?]52;c;AAAA? Gear", MuteKeyCommand.ActionName(named));
    }

    private Task<int> Run(bool send, bool test, string input = "", bool stopped = false) =>
        MuteKeyCommand.RunAsync(
            _store,
            () => _bindings,
            new RecordingKeyboard(_keyboard, _events),
            (time, _) =>
            {
                _events.Add($"wait {time.TotalSeconds}");
                return stopped ? Task.FromCanceled(new CancellationToken(canceled: true)) : Task.CompletedTask;
            },
            send,
            test,
            new StringReader(input),
            _output,
            TestContext.Current.CancellationToken);

    private List<string> Events() => _events;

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

    /// <summary>Keeps each step sent beside the waits, in order.</summary>
    private sealed class RecordingKeyboard(FakeGameKeyboard inner, List<string> events) : IGameKeyboard
    {
        public bool GameHasFocus() => inner.GameHasFocus();

        public bool Send(ReadOnlySpan<InputStep> steps)
        {
            var sent = inner.Send(steps);
            if (sent)
            {
                foreach (var step in steps)
                {
                    events.Add(step.ToString());
                }
            }

            return sent;
        }
    }
}
