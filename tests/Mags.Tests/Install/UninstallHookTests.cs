using Mags.Install;
using Mags.Tests.App;

namespace Mags.Tests.Install;

public sealed class UninstallHookTests
{
    private const string ThisInstall = @"C:\Users\Player\AppData\Local\MagsApp\current\Mags.exe";

    private readonly string _mutex = $@"Local\Mags.Tests.App.{Guid.NewGuid():N}";
    private readonly FakeRunKey _key = new();
    private readonly List<string> _steps = [];

    [Fact]
    public void Run_AsksTheAppToQuitThenWaitsAtMostTwentySeconds()
    {
        var hook = new UninstallHook(
            () =>
            {
                _steps.Add("quit");
                return true;
            },
            wait =>
            {
                _steps.Add($"wait {wait.TotalSeconds}");
                return true;
            },
            _key,
            ThisInstall);

        Assert.True(hook.Run());

        Assert.Equal(["quit", "wait 20"], _steps);
    }

    [Fact]
    public void Run_NoQuitToSet_StillWaitsAndSeesToTheRunKey()
    {
        _key.Value = $"\"{ThisInstall}\"";
        var hook = new UninstallHook(() => false, _ => true, _key, ThisInstall);

        Assert.True(hook.Run());

        Assert.Null(_key.Value);
    }

    [Theory]
    [InlineData("\"C:\\Users\\Player\\AppData\\Local\\MagsApp\\current\\Mags.exe\"")]
    [InlineData("\"c:\\users\\player\\appdata\\local\\magsapp\\current\\mags.exe\"")]
    [InlineData("C:\\Users\\Player\\AppData\\Local\\MagsApp\\current\\Mags.exe")]
    public void Run_TheRunKeyNamesThisInstall_DeletesIt(string value)
    {
        _key.Value = value;

        new UninstallHook(() => true, _ => true, _key, ThisInstall).Run();

        Assert.Null(_key.Value);
    }

    [Fact]
    public void Run_TheRunKeyNamesAnotherCopy_LeavesIt()
    {
        const string other = "\"C:\\Dev\\quartermaster\\artifacts\\publish\\Mags.exe\"";
        _key.Value = other;

        new UninstallHook(() => true, _ => true, _key, ThisInstall).Run();

        Assert.Equal(other, _key.Value);
    }

    [Fact]
    public void Run_NoRunKeyValue_LeavesTheKeyAsItIs()
    {
        _key.Values["Other"] = "\"C:\\Other\\Other.exe\"";

        new UninstallHook(() => true, _ => true, _key, ThisInstall).Run();

        Assert.Equal(["Other"], _key.Values.Keys);
    }

    [Fact]
    public void AppEnded_NoAppRunning_IsTrueAtOnce() =>
        Assert.True(UninstallHook.AppEnded(_mutex, TimeSpan.Zero));

    [Fact]
    public void AppEnded_TheAppEndsWithinTheWait_IsTrue()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: true);
        held.Wait(TestContext.Current.CancellationToken);

        release.Set();

        Assert.True(UninstallHook.AppEnded(_mutex, TimeSpan.FromSeconds(10)));
        app.Join();
    }

    [Fact]
    public void AppEnded_TheAppsThreadEndsHoldingIt_IsTrue()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: false);
        held.Wait(TestContext.Current.CancellationToken);

        release.Set();

        Assert.True(UninstallHook.AppEnded(_mutex, TimeSpan.FromSeconds(10)));
        app.Join();
    }

    [Fact]
    public void AppEnded_TheWaitPasses_IsFalse()
    {
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var app = HoldTheMutex(held, release, releaseIt: true);
        held.Wait(TestContext.Current.CancellationToken);

        Assert.False(UninstallHook.AppEnded(_mutex, TimeSpan.FromMilliseconds(200)));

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
