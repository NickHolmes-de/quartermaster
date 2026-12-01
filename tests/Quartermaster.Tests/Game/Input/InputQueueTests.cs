using Quartermaster.Game.Bindings;
using Quartermaster.Game.Input;
using Quartermaster.Logging;

namespace Quartermaster.Tests.Game.Input;

public sealed class InputQueueTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static readonly ActionId Gear = new("spaceship_movement", "v_toggle_landing_system");
    private static readonly ActionId Boost = new("spaceship_movement", "v_afterburner");
    private static readonly ActionId Look = new("spaceship_view", "v_view_look_behind");
    private static readonly ActionId Unbound = new("spaceship_view", "v_view_cycle_fwd");
    private static readonly ActionId Missing = new("spaceship_view", "v_no_such_action");

    private static readonly ActionId Lights = new("spaceship_general", "v_lights");
    private static readonly ActionId Ping = new("spaceship_radar", "v_invoke_ping");

    private readonly FakeKeyboard _keyboard = new();
    private readonly List<string> _events = [];
    private readonly StringWriter _logText = new();
    private readonly StepClock _time = new(Now);
    private readonly FakeActionService _service;
    private readonly InputQueue _queue;

    public InputQueueTests()
    {
        _service = new FakeActionService(_keyboard.Log);
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var bindings = ActionBindings.Merge(
            [
                new("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "Flight", "Landing Gear"),
                new("spaceship_movement", "v_afterburner", "kb1_lalt+lshift", "hold", "Flight", "Boost"),
                new("spaceship_view", "v_view_look_behind", "kb1_mouse3", "hold", "View", "Look Behind"),
                new("spaceship_view", "v_view_cycle_fwd", "", "tap", "View", "Cycle Forward"),
                new("spaceship_general", "v_lights", "kb1_l", "tap", "Flight", "Lights"),
                new("spaceship_radar", "v_invoke_ping", "kb1_tab", "hold", "Flight", "Ping"),
            ],
            new Dictionary<ActionId, PlayerRebind>(),
            log);
        _queue = new InputQueue(
            _keyboard,
            () => bindings,
            _service,
            (time, _) =>
            {
                _keyboard.Log.Add($"wait {time.TotalMilliseconds:0} ms");
                return Task.CompletedTask;
            },
            work => work(),
            (action, at) => _events.Add($"sent {action.Name} at {at:HH:mm:ss}"),
            _time,
            log);
    }

    public void Dispose() => _logText.Dispose();

    [Fact]
    public async Task Send_AnActionTheServiceTakes_GoesThroughItAndReportsTheAction()
    {
        _service.Take(Lights.Name);

        _queue.Send(Lights, new DoubleTap(), Done);
        await RunQueue();

        Assert.Equal(["trigger v_lights"], _keyboard.Log);
        Assert.Equal(["sent v_lights at 12:00:00", "done True"], _events);
    }

    [Fact]
    public async Task Send_AnActionTheServiceDoesNotTake_GoesAsScanCodes()
    {
        _service.Take(Lights.Name);

        _queue.Send(Gear, new Tap(), Done);
        await RunQueue();

        Assert.Equal(["focus?", "n down", "wait 50 ms", "n up"], _keyboard.Log);
        Assert.Equal(["sent v_toggle_landing_system at 12:00:00", "done True"], _events);
    }

    [Theory]
    [InlineData((int)TriggerStatus.Ok, "OK", true)]
    [InlineData((int)TriggerStatus.Filtered, "FILTERED", true)]
    [InlineData((int)TriggerStatus.MapInactive, "MAP_INACTIVE", false)]
    [InlineData((int)TriggerStatus.Failed, "FAILED", false)]
    [InlineData((int)TriggerStatus.Other, "RATE_LIMITED", false)]
    public async Task Send_TheGamesAnswer_SaysWhetherItWasSent(int status, string name, bool sent)
    {
        _service.Take(Lights.Name).Answers.Enqueue(new TriggerAnswer((TriggerStatus)status, name));

        _queue.Send(Lights, new Tap(), Done);
        await RunQueue();

        // A refused action is not sent again as scan codes.
        Assert.Equal(["trigger v_lights"], _keyboard.Log);
        Assert.Equal(sent ? ["sent v_lights at 12:00:00", "done True"] : ["done False"], _events);
        Assert.Equal(!sent, _logText.ToString().Contains($"answered {name}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Send_ACallThatFails_IsNotSentAgainAsScanCodes()
    {
        _service.Take(Lights.Name).Answers.Enqueue(null);

        _queue.Send(Lights, new Tap(), Done);
        await RunQueue();

        Assert.Equal(["trigger v_lights"], _keyboard.Log);
        Assert.Equal(["done False"], _events);
        Assert.Contains("the telemetry service failed", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_AnActionThroughTheService_WaitsForAPressAheadOfIt()
    {
        _service.Take(Lights.Name);

        _queue.Send(Gear, new HoldFor(TimeSpan.FromSeconds(1)), Done);
        _queue.Send(Lights, new Tap(), Done);
        _queue.Send(Gear, new Tap(), Done);
        await RunQueue();

        Assert.Equal(
            ["focus?", "n down", "wait 1000 ms", "n up", "trigger v_lights", "focus?", "n down", "wait 50 ms", "n up"],
            _keyboard.Log);
    }

    [Fact]
    public async Task Send_AHoldForASetTime_OfAnActionThatCanBeHeld_GivesTheServiceItsTime()
    {
        _service.Take(Ping.Name, holdable: true).Take(Lights.Name);

        _queue.Send(Ping, new HoldFor(TimeSpan.FromMilliseconds(800)), Done);
        _queue.Send(Lights, new HoldFor(TimeSpan.FromMilliseconds(800)), Done);
        await RunQueue();

        Assert.Equal(["trigger v_invoke_ping hold 800 ms", "trigger v_lights"], _keyboard.Log);
    }

    [Fact]
    public async Task Hold_OfAnActionThatCanBeHeld_IsRunAtTheReleaseWithTheTimeHeld()
    {
        _service.Take(Ping.Name, holdable: true);
        var held = _queue.Hold(Ping, Done);
        var running = _queue.RunAsync(TestContext.Current.CancellationToken);
        await WaitUntil(() => held.ServiceHold is not null);

        _time.Advance(TimeSpan.FromMilliseconds(1200));
        held.Release();
        _queue.Complete();
        await running;

        Assert.Equal(["trigger v_invoke_ping hold 1200 ms"], _keyboard.Log);
        Assert.Equal(["sent v_invoke_ping at 12:00:01", "done True"], _events);
    }

    [Fact]
    public async Task Hold_OfAnActionThatCantBeHeld_IsRunAtTheDown()
    {
        _service.Take(Lights.Name);

        var held = _queue.Hold(Lights, Done);
        held.Release();
        await RunQueue();

        Assert.Equal(["trigger v_lights"], _keyboard.Log);
        Assert.Equal(["sent v_lights at 12:00:00", "done True"], _events);
    }

    [Fact]
    public async Task Send_ATap_SendsItsStepsAndReportsTheAction()
    {
        _queue.Send(Gear, new Tap(), Done);
        await RunQueue();

        Assert.Equal(["focus?", "n down", "wait 50 ms", "n up"], _keyboard.Log);
        Assert.Equal(["sent v_toggle_landing_system at 12:00:00", "done True"], _events);
    }

    [Fact]
    public async Task Send_TwoPresses_SendsThemInTheOrderOfThePresses()
    {
        _queue.Send(Gear, new DoubleTap(), Done);
        _queue.Send(Gear, new HoldFor(TimeSpan.FromSeconds(1)), Done);
        await RunQueue();

        Assert.Equal(
            [
                "focus?", "n down", "wait 50 ms", "n up", "wait 50 ms", "focus?", "n down", "wait 50 ms", "n up",
                "focus?", "n down", "wait 1000 ms", "n up",
            ],
            _keyboard.Log);
        Assert.Equal(4, _events.Count);
    }

    [Fact]
    public async Task Send_TheGameWithoutTheFocus_SendsNothingAndFails()
    {
        _keyboard.Focus.Enqueue(false);

        _queue.Send(Gear, new Tap(), Done);
        await RunQueue();

        Assert.Equal(["focus?"], _keyboard.Log);
        Assert.Equal(["done False"], _events);
    }

    [Fact]
    public async Task Send_TheFocusLostBetweenTwoTaps_LetsGoAndFails()
    {
        _keyboard.Focus.Enqueue(true);
        _keyboard.Focus.Enqueue(false);
        _queue.Send(Gear, new DoubleTap(), Done);
        await RunQueue();

        Assert.Equal(["focus?", "n down", "wait 50 ms", "n up", "wait 50 ms", "focus?"], _keyboard.Log);
        Assert.Equal(["done False"], _events);
    }

    [Fact]
    public async Task Send_WindowsRefusingTheKey_LetsGoOfTheModifiersAndFails()
    {
        var press = TimeSpan.FromMilliseconds(300);
        _keyboard.Refuse = step => step == "lshift down";

        _queue.Send(Boost, new HoldFor(press), Done);
        await RunQueue();

        Assert.Equal(["focus?", "lalt down", "wait 20 ms", "focus?", "lshift down (refused)", "lalt up"], _keyboard.Log);
        Assert.Equal(["done False"], _events);
    }

    [Theory]
    [MemberData(nameof(UnsendableActions))]
    public async Task Send_AnActionThatCantBeSent_SendsNothingAndFails(string actionMap, string name)
    {
        _queue.Send(new ActionId(actionMap, name), new Tap(), Done);
        await RunQueue();

        Assert.Empty(_keyboard.Log);
        Assert.Equal(["done False"], _events);
    }

    public static TheoryData<string, string> UnsendableActions() => new()
    {
        { Look.ActionMap, Look.Name },
        { Unbound.ActionMap, Unbound.Name },
        { Missing.ActionMap, Missing.Name },
    };

    [Fact]
    public async Task Hold_ThenRelease_PutsTheKeyDownAndLetsGoInReverse()
    {
        var held = _queue.Hold(Boost, Done);
        held.Release();
        held.Release();
        await RunQueue();

        Assert.Equal(["focus?", "lalt down", "wait 20 ms", "focus?", "lshift down", "lshift up", "lalt up"], _keyboard.Log);
        Assert.Equal(["sent v_afterburner at 12:00:00", "done True"], _events);
    }

    [Fact]
    public async Task Hold_ADownThatFailed_SendsNoUpAtTheRelease()
    {
        _keyboard.Focus.Enqueue(false);

        _queue.Hold(Boost, Done).Release();
        await RunQueue();

        Assert.Equal(["focus?"], _keyboard.Log);
        Assert.Equal(["done False"], _events);
    }

    [Fact]
    public async Task Hold_APressBetweenTheDownAndTheRelease_IsSentBetweenThem()
    {
        var held = _queue.Hold(Boost, Done);
        _queue.Send(Gear, new Tap(), Done);
        held.Release();
        await RunQueue();

        Assert.Equal(
            ["focus?", "lalt down", "wait 20 ms", "focus?", "lshift down", "focus?", "n down", "wait 50 ms", "n up", "lshift up", "lalt up"],
            _keyboard.Log);
    }

    [Fact]
    public void Send_AHold_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => _queue.Send(Gear, new Hold(), Done));
    }

    [Fact]
    public async Task Send_NotSent_SaysWhyToACallerThatAsks()
    {
        var outcomes = new List<SendOutcome>();
        _keyboard.Focus.Enqueue(false);
        _keyboard.Refuse = text => text == "l down";

        _queue.Send(Gear, new Tap(), outcomes.Add);
        _queue.Send(new ActionId("spaceship_view", "v_view_cycle_fwd"), new Tap(), outcomes.Add);
        _queue.Send(new ActionId("spaceship_view", "v_view_look_behind"), new Tap(), outcomes.Add);
        _queue.Send(new ActionId("spaceship_view", "v_unknown"), new Tap(), outcomes.Add);
        _queue.Send(Lights, new Tap(), outcomes.Add);
        _queue.Send(Gear, new Tap(), outcomes.Add);
        await RunQueue();

        Assert.Equal(
            [SendOutcome.NoFocus, SendOutcome.NotBound, SendOutcome.NoScanCode, SendOutcome.NotInTable, SendOutcome.Refused, SendOutcome.Sent],
            outcomes);
    }

    [Fact]
    public async Task RunAsync_CancelledDuringAPress_LetsGoOfItsKeys()
    {
        var (queue, keyboard) = QueueThatWaits();
        queue.Send(Boost, new HoldFor(TimeSpan.FromSeconds(1.6)), Done);
        using var stop = new CancellationTokenSource();
        var running = queue.RunAsync(stop.Token);
        await WaitUntil(() => keyboard.Log.Contains("lshift down"));

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);

        Assert.Equal(["focus?", "lalt down", "focus?", "lshift down", "lshift up", "lalt up"], keyboard.Log);
    }

    [Fact]
    public async Task RunAsync_CancelledBeforeAHoldsRelease_LetsGoOfItsKeys()
    {
        var (queue, keyboard) = QueueThatWaits();
        var held = queue.Hold(Gear, Done);
        using var stop = new CancellationTokenSource();
        var running = queue.RunAsync(stop.Token);
        await WaitUntil(() => _events.Count > 0);

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        held.Release();

        Assert.Equal(["focus?", "n down", "n up"], keyboard.Log);
    }

    [Fact]
    public async Task RunAsync_CompletedBeforeAHoldsRelease_LetsGoOfItsKeys()
    {
        _queue.Hold(Gear, Done);
        await RunQueue();

        Assert.Equal(["focus?", "n down", "n up"], _keyboard.Log);
    }

    /// <summary>A queue whose waits last until they are cancelled, but for the modifiers' 20 ms, as the app's at the shutdown.</summary>
    private (InputQueue Queue, FakeKeyboard Keyboard) QueueThatWaits()
    {
        var keyboard = new FakeKeyboard();
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var bindings = ActionBindings.Merge(
            [
                new("spaceship_movement", "v_toggle_landing_system", "kb1_n", "tap", "Flight", "Landing Gear"),
                new("spaceship_movement", "v_afterburner", "kb1_lalt+lshift", "hold", "Flight", "Boost"),
            ],
            new Dictionary<ActionId, PlayerRebind>(),
            log);
        var queue = new InputQueue(
            keyboard,
            () => bindings,
            null,
            (time, cancellation) => time < TimeSpan.FromMilliseconds(50)
                ? Task.CompletedTask
                : Task.Delay(Timeout.InfiniteTimeSpan, cancellation),
            work => work(),
            (_, _) => { },
            _time,
            log);
        return (queue, keyboard);
    }

    private void Done(bool sent) => _events.Add($"done {sent}");

    /// <summary>Waits until the queue, running on another thread, has got as far as the condition says.</summary>
    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var tries = 0; !condition(); tries++)
        {
            Assert.True(tries < 500, "The queue did not get there in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private Task RunQueue()
    {
        _queue.Complete();
        return _queue.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Logs each focus check and each step sent; the game has the focus unless a queued answer says not.</summary>
    private sealed class FakeKeyboard : IGameKeyboard
    {
        public List<string> Log { get; } = [];

        public Queue<bool> Focus { get; } = new();

        public Func<string, bool> Refuse { get; set; } = _ => false;

        public bool GameHasFocus()
        {
            Log.Add("focus?");
            return !Focus.TryDequeue(out var focus) || focus;
        }

        public bool Send(IReadOnlyList<InputStep> steps)
        {
            foreach (var step in steps)
            {
                var text = step.ToString();
                if (Refuse(text))
                {
                    Log.Add($"{text} (refused)");
                    return false;
                }

                Log.Add(text);
            }

            return true;
        }
    }

    /// <summary>A clock that moves only when told, for both the time and the timestamps.</summary>
    private sealed class StepClock(DateTimeOffset start) : TimeProvider
    {
        private long _ticks = start.UtcTicks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);

        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
    }
}
