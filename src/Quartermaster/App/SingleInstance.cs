namespace Quartermaster.App;

/// <summary>
/// The guard that lets one background app run in a Windows session (docs/app.md "The Process"): a named
/// mutex that the first start holds until its process ends.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    /// <summary>The mutex's name; <c>Local\</c> is the player's own session.</summary>
    public const string MutexName = @"Local\Quartermaster.BackgroundApp";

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
}
