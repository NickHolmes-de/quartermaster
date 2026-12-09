using System.ComponentModel;
using Mags.Voice.Native;

namespace Mags.Tests.Voice;

/// <summary>
/// The process's one Raw Input reader and its listeners (docs/voice-listening.md "Reading the Button"): the devices
/// registered are the listeners' union, the first starts the thread, none is registered once the last has left, and a
/// listener that has left is called no more. The thread is a fake, so that no window is made.
/// </summary>
public sealed class RawInputReaderTests : IDisposable
{
    private static readonly Action<nint> Ignore = _ => { };

    private readonly FakeThread _thread = new();
    private readonly RawInputReader _reader;

    public RawInputReaderTests() => _reader = new RawInputReader(listeners => _thread.Made(listeners));

    public void Dispose() => _reader.Dispose();

    [Fact]
    public void Listen_FirstListener_StartsTheThreadWithItsDevices()
    {
        _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });

        Assert.Equal(1, _thread.Starts);
        Assert.All(_thread.Registered, devices => Assert.Equal(RawInputDevices.Keyboard, devices));
    }

    [Fact]
    public void Listen_TwoListeners_RegistersTheirUnionOnTheThreadStartedOnce()
    {
        _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });
        _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });

        Assert.Equal(1, _thread.Starts);
        Assert.Equal(RawInputDevices.Keyboard | RawInputDevices.Controllers, _thread.Registered[^1]);
    }

    [Fact]
    public void Leave_OneOfTwo_KeepsTheOthersDevices()
    {
        var keys = _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });
        _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });

        Assert.True(keys.Leave());

        Assert.Equal(RawInputDevices.Controllers, _thread.Registered[^1]);
    }

    [Fact]
    public void Leave_LastListener_RegistersNothing()
    {
        var keys = _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });
        var controllers = _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });

        keys.Leave();
        controllers.Leave();

        Assert.Equal(RawInputDevices.None, _thread.Registered[^1]);
    }

    [Fact]
    public void Input_KeyboardInput_ReachesOnlyTheListenersOfTheKeyboard()
    {
        var keys = 0;
        var controllers = 0;
        _reader.Listen(RawInputDevices.Keyboard, _ => keys++, () => { });
        _reader.Listen(RawInputDevices.Controllers, _ => controllers++, () => { });

        _thread.Listeners!.Input(RawInputDevices.Keyboard, 1);

        Assert.Equal((1, 0), (keys, controllers));
    }

    [Fact]
    public void Input_AfterLeaving_ListenerIsNotCalled()
    {
        var calls = 0;
        var changes = 0;
        var listener = _reader.Listen(RawInputDevices.Keyboard, _ => calls++, () => changes++);

        listener.Leave();
        _thread.Listeners!.Input(RawInputDevices.Keyboard, 1);
        _thread.Listeners.DevicesChanged();

        Assert.Equal((0, 0), (calls, changes));
    }

    [Fact]
    public async Task Leave_DuringACallOnAnotherThread_ReturnsOnlyOnceTheCallEnded()
    {
        using var inCall = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ended = false;
        var listener = _reader.Listen(
            RawInputDevices.Keyboard,
            _ =>
            {
                inCall.Set();
                release.Wait(TestContext.Current.CancellationToken);
                ended = true;
            },
            () => { });
        var call = Task.Run(() => _thread.Listeners!.Input(RawInputDevices.Keyboard, 1), TestContext.Current.CancellationToken);
        inCall.Wait(TestContext.Current.CancellationToken);

        var leaving = Task.Run(listener.Leave, TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(leaving.IsCompleted);
        release.Set();

        Assert.True(await leaving);
        Assert.True(ended);
        await call;
    }

    [Fact]
    public void Leave_FromItsOwnCall_ReturnsTrue()
    {
        RawInputListener? listener = null;
        bool? left = null;
        listener = _reader.Listen(RawInputDevices.Keyboard, _ => left = listener!.Leave(), () => { });

        _thread.Listeners!.Input(RawInputDevices.Keyboard, 1);

        Assert.True(left);
        Assert.Equal(RawInputDevices.None, _thread.Listeners.Needs);
    }

    [Fact]
    public void Listen_StartFails_TheListenerIsTakenOutAndTheNextStartsAThreadAfresh()
    {
        _thread.FailStart = true;
        Assert.Throws<Win32Exception>(() => _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { }));
        Assert.Equal(RawInputDevices.None, _thread.Listeners!.Needs);

        _thread.FailStart = false;
        _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });

        Assert.Equal(2, _thread.Starts);
        Assert.Equal(RawInputDevices.Controllers, _thread.Registered[^1]);
    }

    [Fact]
    public void Listen_RegisterFails_TheListenerIsTakenOutAndTheOthersDevicesStay()
    {
        _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });
        _thread.FailRegister = true;

        var calls = 0;
        Assert.Throws<Win32Exception>(() => _reader.Listen(RawInputDevices.Keyboard, _ => calls++, () => { }));
        _thread.Listeners!.Input(RawInputDevices.Keyboard, 1);

        Assert.Equal(RawInputDevices.Controllers, _thread.Registered[^1]);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Listen_ThreadEndedOnItsOwn_StartsAThreadAfresh()
    {
        _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });
        _thread.Last!.EndOnItsOwn();

        _reader.Listen(RawInputDevices.Controllers, Ignore, () => { });

        Assert.Equal(2, _thread.Starts);
        Assert.Equal(RawInputDevices.Keyboard | RawInputDevices.Controllers, _thread.Registered[^1]);
    }

    [Fact]
    public void Listen_AfterDispose_Throws()
    {
        _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { });

        _reader.Dispose();

        Assert.Equal(1, _thread.Closes);
        Assert.Throws<ObjectDisposedException>(() => _reader.Listen(RawInputDevices.Keyboard, Ignore, () => { }));
    }

    /// <summary>
    /// Registers at once what the listeners need, as the window does on its thread, and records each registration.
    /// </summary>
    private sealed class FakeThread
    {
        public RawInputListeners? Listeners { get; private set; }

        public List<RawInputDevices> Registered { get; } = [];

        public int Starts { get; private set; }

        public int Closes { get; private set; }

        public bool FailStart { get; set; }

        public bool FailRegister { get; set; }

        public Thread? Last { get; private set; }

        public Thread Made(RawInputListeners listeners)
        {
            Listeners = listeners;
            Last = new Thread(this);
            return Last;
        }

        public sealed class Thread(FakeThread fake) : IRawInputThread
        {
            public bool Running { get; private set; }

            public void Start(RawInputDevices needs)
            {
                fake.Starts++;
                if (fake.FailStart)
                {
                    throw new Win32Exception(5);
                }

                Running = true;
                fake.Registered.Add(needs);
            }

            public void Register(RawInputDevices needs)
            {
                if (fake.FailRegister)
                {
                    throw new Win32Exception(5);
                }

                fake.Registered.Add(needs);
            }

            public void Changed() => fake.Registered.Add(fake.Listeners!.Needs);

            public void EndOnItsOwn() => Running = false;

            public bool Close()
            {
                fake.Closes++;
                Running = false;
                return true;
            }
        }
    }
}
