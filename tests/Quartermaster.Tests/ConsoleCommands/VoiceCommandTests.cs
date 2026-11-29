using Quartermaster.App;
using Quartermaster.ConsoleCommands;
using Quartermaster.Game.Bindings;
using Quartermaster.Logging;
using Quartermaster.Tests.Game.Bindings;
using Quartermaster.Voice.Buttons;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class VoiceCommandTests : IDisposable
{
    private static readonly PushToTalkButton RightCtrl = PushToTalkButton.Key(0x1D, extended: true);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly StringWriter _output = new();
    private readonly AppLog _log;
    private readonly SettingsStore _store;
    private readonly ActionBindings _bindings;
    private readonly FakePicker _picker = new();

    public VoiceCommandTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _store = new SettingsStore(Path.Combine(_folder, SettingsStore.FileName), _log);
        _bindings = ActionBindings.Merge(BindingSamples.Defaults, new Dictionary<ActionId, PlayerRebind>(), _log);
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
    public async Task Pick_APress_KeepsTheButtonAndOtherSettings()
    {
        _store.Save(new Settings { StartWithWindows = false });
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));

        Assert.Equal(0, await Pick(PushToTalkMode.Shared, string.Empty));

        var settings = _store.Load();
        Assert.Equal(RightCtrl, settings.SharedButton);
        Assert.False(settings.StartWithWindows);
        Assert.Contains("Right Ctrl is the shared push-to-talk button.", _output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Right Ctrl", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_NothingPressed_Exits1()
    {
        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Null(_store.Load().SharedButton);
    }

    [Fact]
    public async Task Pick_TheOtherModesButton_IsRefused()
    {
        _store.Save(new Settings { PrivateButton = RightCtrl });
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));

        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Null(_store.Load().SharedButton);
        Assert.Contains("is the private button already", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_TheMuteKey_IsRefused()
    {
        _picker.Picks.Enqueue(new PickedButton(PushToTalkButton.Key(0x64, extended: false), "F13"));

        Assert.Equal(1, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Contains("is the voice chat's mute key", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pick_AKeyBoundInTheGame_WarnsAndKeepsIt()
    {
        _picker.Picks.Enqueue(new PickedButton(PushToTalkButton.Key(0x3E, extended: false), "F4"));

        Assert.Equal(0, await Pick(PushToTalkMode.Shared, string.Empty));

        Assert.Contains("F4 is bound in the game to Cycle camera view", _output.ToString(), StringComparison.Ordinal);
        Assert.NotNull(_store.Load().SharedButton);
    }

    [Fact]
    public async Task Pick_Private_OffersTheSharedOne()
    {
        _picker.Picks.Enqueue(new PickedButton(RightCtrl, "Right Ctrl"));
        var trigger = PushToTalkButton.Controller(0xBEEF, 0xCAFE, "path", 5);
        _picker.Picks.Enqueue(new PickedButton(trigger, "button 5 on a controller BEEF:CAFE"));

        Assert.Equal(0, await Pick(PushToTalkMode.Private, "y\n"));

        var settings = _store.Load();
        Assert.Equal(RightCtrl, settings.PrivateButton);
        Assert.Equal(trigger, settings.SharedButton);
    }

    [Fact]
    public void Clear_ForgetsTheButton()
    {
        _store.Save(new Settings { PrivateButton = RightCtrl, SharedButton = RightCtrl with { ScanCode = 0x1E } });

        Assert.Equal(0, VoiceCommand.Clear(PushToTalkMode.Private, _store, _output));

        var settings = _store.Load();
        Assert.Null(settings.PrivateButton);
        Assert.NotNull(settings.SharedButton);
    }

    private Task<int> Pick(PushToTalkMode mode, string input) =>
        VoiceCommand.PickAsync(mode, _picker, _store, () => _bindings, new StringReader(input), _output, TestContext.Current.CancellationToken);

    private sealed class FakePicker : IButtonPicker
    {
        public Queue<PickedButton> Picks { get; } = [];

        public Task<PickedButton?> PickAsync(TimeSpan wait, CancellationToken cancellation) =>
            Task.FromResult(Picks.TryDequeue(out var picked) ? picked : null);
    }
}
