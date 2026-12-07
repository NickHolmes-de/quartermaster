using Mags.App;

namespace Mags.Tests.App;

public sealed class SingleInstanceTests
{
    private readonly string _mutex = $@"Local\Mags.Tests.App.{Guid.NewGuid():N}";

    [Fact]
    public void Released_NoAppRunning_IsTrueAtOnce() =>
        Assert.True(SingleInstance.Released(_mutex, TimeSpan.Zero));

    [Fact]
    public void Released_TheAppEndsWithinTheWait_IsTrue()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: true);
        held.Wait(TestContext.Current.CancellationToken);

        release.Set();

        Assert.True(SingleInstance.Released(_mutex, TimeSpan.FromSeconds(10)));
        app.Join();
    }

    [Fact]
    public void Released_TheAppsThreadEndsHoldingIt_IsTrue()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: false);
        held.Wait(TestContext.Current.CancellationToken);

        release.Set();

        Assert.True(SingleInstance.Released(_mutex, TimeSpan.FromSeconds(10)));
        app.Join();
    }

    [Fact]
    public void Released_TheWaitPasses_IsFalse()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: true);
        held.Wait(TestContext.Current.CancellationToken);

        Assert.False(SingleInstance.Released(_mutex, TimeSpan.FromMilliseconds(200)));

        release.Set();
        app.Join();
    }

    /// <summary>
    /// Holds the mutex on a thread of its own, as the app's does, until <paramref name="release"/> is set: then releases it,
    /// or ends without, as a process that exits holding it does.
    /// </summary>
    private Thread HoldTheMutex(ManualResetEventSlim held, ManualResetEventSlim release, bool releaseIt)
    {
        var thread = new Thread(() =>
        {
            using var mutex = new Mutex(initiallyOwned: true, _mutex);
            held.Set();
            release.Wait();
            if (releaseIt)
            {
                mutex.ReleaseMutex();
            }
        });
        thread.Start();
        return thread;
    }
}
