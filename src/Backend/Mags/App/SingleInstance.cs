namespace Mags.App;

/// <summary>
/// The guard that lets one background app run in a Windows session (docs/app.md "The Process"): a named
/// mutex that the first start holds until its process ends.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>The mutex's name; <c>Local\</c> is the player's own session.</summary>
    public const string MutexName = @"Local\Mags.BackgroundApp";

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>
    /// Takes the guard, or returns null when another start holds it.
    /// </summary>
    public static SingleInstance? TryAcquire(string name = MutexName)
    {
        var mutex = new Mutex(initiallyOwned: true, name, out var created);
        if (created)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        return null;
    }

    public void Dispose() => _mutex.Dispose();

    /// <summary>
    /// Waits for at most <paramref name="wait"/> for the mutex <paramref name="name"/>, a single instance's, to be released:
    /// true once it is, or when no process holds it, and false when the wait passed or the mutex can't be opened. With no
    /// wait, it says whether the instance is running now.
    /// </summary>
    public static bool Released(string name, TimeSpan wait)
    {
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        Mutex? mutex;
        try
        {
            if (!Mutex.TryOpenExisting(name, out mutex))
            {
                return true;
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return false;
        }

        using (mutex)
        {
            bool taken;
            try
            {
                taken = mutex.WaitOne(wait);
            }
            catch (AbandonedMutexException)
            {
                // Its process ended holding it, as an app's does: the mutex is ours now.
                taken = true;
            }

            if (taken)
            {
                mutex.ReleaseMutex();
            }

            return taken;
        }
    }
}
