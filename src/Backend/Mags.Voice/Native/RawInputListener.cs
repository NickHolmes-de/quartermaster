namespace Mags.Voice.Native;

/// <summary>
/// One listener of the <see cref="RawInputReader"/>: the devices it reads, and what it is handed, on the reader's thread
/// (docs/voice-listening.md "Reading the Button"). It drops at once anything not its own (DATA-21).
/// </summary>
public sealed class RawInputListener : IDisposable
{
    private readonly RawInputReader _reader;
    private volatile bool _left;

    internal RawInputListener(RawInputReader reader, RawInputDevices devices, Action<nint> input, Action devicesChanged)
    {
        _reader = reader;
        Devices = devices;
        Input = input;
        DevicesChanged = devicesChanged;
    }

    /// <summary>The devices it reads.</summary>
    public RawInputDevices Devices { get; }

    /// <summary>Takes a <c>WM_INPUT</c>'s handle of its data.</summary>
    internal Action<nint> Input { get; }

    /// <summary>Called when a device arrives or goes away.</summary>
    internal Action DevicesChanged { get; }

    /// <summary>Held while it is called, so that its leaving waits for a call in progress.</summary>
    internal Lock Calls { get; } = new();

    /// <summary>Whether it has left, so that it is handed nothing more.</summary>
    internal bool Left => _left;

    /// <summary>
    /// Stops listening. True when it is called no more once this returns; false when a call in progress did not end
    /// within <see cref="RawInputReader.EndWait"/>, and then that call may still be running.
    /// </summary>
    public bool Leave() => _reader.Leave(this);

    /// <summary>Stops listening as <see cref="Leave"/> does.</summary>
    public void Dispose() => Leave();

    /// <summary>Marks it left, so that the reader hands it nothing more.</summary>
    internal void MarkLeft() => _left = true;
}
