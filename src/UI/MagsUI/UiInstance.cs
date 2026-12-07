using MagsUI.Native;

namespace MagsUI;

/// <summary>
/// The guard that lets one UI process run in a Windows session (docs/app.md "The UI Executable"): a named mutex the
/// first start holds until it exits, and a named event a second start sets, so that the first brings its window forward
/// and the second exits.
/// </summary>
internal sealed class UiInstance : IDisposable
{
    /// <summary>The mutex's name; <c>Local\</c> is the player's own session.</summary>
    public const string MutexName = Mags.Protocol.UiInstanceName.Mutex;

    /// <summary>The event a second start sets.</summary>
    public const string ShowName = @"Local\MagsUI.Show";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private readonly RegisteredWaitHandle _wait;
    private bool _disposed;

    private UiInstance(Mutex mutex, EventWaitHandle show, Action bringForward)
    {
        _mutex = mutex;
        _show = show;
        _wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => bringForward(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>
    /// Takes the guard, calling <paramref name="bringForward"/> on a pool thread each time a later start asks; or,
    /// when another start holds it, asks that one to bring its window forward, if <paramref name="askFirst"/>, and
    /// returns null.
    /// </summary>
    public static UiInstance? TryAcquire(Action bringForward, bool askFirst = true, string mutexName = MutexName, string showName = ShowName)
    {
        // The event is made before the mutex is taken, so that a second start that finds the mutex finds the event.
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, showName);
        var mutex = new Mutex(initiallyOwned: true, mutexName, out var created);
        if (created)
        {
            return new UiInstance(mutex, show, bringForward);
        }

        mutex.Dispose();
        if (!askFirst)
        {
            show.Dispose();
            return null;
        }

        // The first start may take the foreground: this start was given it by the background app's click.
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        show.Set();
        show.Dispose();
        return null;
    }

    /// <summary>Gives the guard up; a second call does nothing. Called on the thread that took it.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wait.Unregister(null);
        _show.Dispose();
        _mutex.Dispose();
    }
}
