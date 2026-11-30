using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Voice.Commands;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.Voice;

/// <summary>A command through the real input queue, with the keyboard and the focus behind <see cref="FakeGameKeyboard"/>.</summary>
public sealed class GameCommandsTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeGameKeyboard _keyboard = new();
    private readonly List<TimeSpan> _waits = [];
    private readonly ActionBindings _bindings;
    private readonly InputQueue _queue;
    private readonly GameCommands _commands;

    public GameCommandsTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _bindings = ActionBindings.Merge(DefaultActions.All, new Dictionary<ActionId, PlayerRebind>(), _log);
        _queue = new InputQueue(
            _keyboard,
            () => _bindings,
            service: null,
            (time, _) =>
            {
                _waits.Add(time);
                return Task.CompletedTask;
            },
            work => work(),
            (_, _) => { },
            TimeProvider.System,
            _log);
        _commands = new GameCommands(_queue, () => _bindings, () => true);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public async Task Send_ABoundCommand_SendsItsKeyOnce()
    {
        var outcome = await SendAsync("toggle landing gear");

        Assert.Equal(SendOutcome.Sent, outcome);
        Assert.Equal(2, _keyboard.Sent.Count);
        Assert.True(_keyboard.Sent[0].Kind == InputStepKind.Down && _keyboard.Sent[1].Kind == InputStepKind.Up);
        Assert.Equal(_keyboard.Sent[0].Key, _keyboard.Sent[1].Key);
    }

    [Fact]
    public async Task Send_WithoutTheFocus_SendsNoKey()
    {
        _keyboard.HasFocus = false;

        Assert.Equal(SendOutcome.NoFocus, await SendAsync("toggle lights"));
        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public async Task Send_ACommandWithNoBinding_IsNotBound()
    {
        Assert.Equal(SendOutcome.NotBound, await SendAsync("deploy landing gear"));
        Assert.Empty(_keyboard.Sent);
    }

    [Fact]
    public async Task Send_SelfDestruct_HoldsItsKeyPastTheThreshold()
    {
        Assert.Equal(SendOutcome.Sent, await SendAsync("self destruct"));

        Assert.Equal([TimeSpan.FromMilliseconds(600)], _waits);
    }

    [Fact]
    public void PressFor_AHoldMode_IsATap()
    {
        var bindings = ActionBindings.Merge(
            [new("seat_general", "v_eject", "kb1_ralt+y", "hold", "Seats", "Eject")],
            new Dictionary<ActionId, PlayerRebind>(),
            _log);

        Assert.IsType<Tap>(GameCommands.PressFor(Phrase("eject"), bindings).Value);
    }

    private static FixedPhrase Phrase(string phrase) => PhraseTable.Commands.Single(c => c.Phrase == phrase);

    private async Task<SendOutcome> SendAsync(string phrase)
    {
        var outcome = new TaskCompletionSource<SendOutcome>();
        _commands.Send(Phrase(phrase), outcome.SetResult);
        _queue.Complete();
        await _queue.RunAsync(TestContext.Current.CancellationToken);
        return await outcome.Task;
    }
}
