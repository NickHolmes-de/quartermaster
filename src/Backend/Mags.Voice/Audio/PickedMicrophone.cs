using Mags.Logging;

namespace Mags.Voice.Audio;

/// <summary>
/// The microphone the player picked, by its ID, and whether it was missing at the last open, so that push-to-talk
/// listened on Windows' default communications device in its place (docs/voice-listening.md "The Audio"). The log says
/// when it goes missing and when it is back, never which device it is (DATA-21). Safe on any thread.
/// </summary>
internal sealed class PickedMicrophone(AppLog log)
{
    private readonly Lock _lock = new();
    private string? _id;
    private bool _missing;

    /// <summary>Raised on the thread that changed <see cref="Missing"/>, outside the lock.</summary>
    public event Action? MissingChanged;

    /// <summary>The device picked; null for Windows' default communications device.</summary>
    public string? Id
    {
        get
        {
            lock (_lock)
            {
                return _id;
            }
        }
    }

    /// <summary>Whether the device picked was missing at the last open; false with none picked.</summary>
    public bool Missing
    {
        get
        {
            lock (_lock)
            {
                return _missing;
            }
        }
    }

    /// <summary>
    /// Picks <paramref name="id"/>, or none for null, from the next open; another device than the one picked forgets
    /// what was missing, and the same one changes nothing, so that the settings read again keep the note.
    /// </summary>
    public void Use(string? id)
    {
        bool wasMissing;
        lock (_lock)
        {
            if (id == _id)
            {
                return;
            }

            _id = id;
            wasMissing = _missing;
            _missing = false;
        }

        if (wasMissing)
        {
            log.Info("Another microphone was picked in place of the missing one");
            MissingChanged?.Invoke();
        }
    }

    /// <summary>
    /// An open found the device picked, <paramref name="id"/> as it was then, connected when
    /// <paramref name="connected"/>; one for none picked or for a device picked since is not taken.
    /// </summary>
    public void Opened(string? id, bool connected)
    {
        lock (_lock)
        {
            if (id is null || id != _id || _missing == !connected)
            {
                return;
            }

            _missing = !connected;
        }

        log.Info(connected ? "The picked microphone is back" : "The picked microphone is missing, so push-to-talk listens on Windows' default");
        MissingChanged?.Invoke();
    }
}
