namespace Quartermaster.Voice.Native;

/// <summary>
/// The samples of one playback stream waiting for the device, as 16-bit samples in a ring of fixed size, so that a
/// clip or a sentence of any length is never held whole and nothing grows on the large object heap
/// (docs/voice-listening.md "The Audio"). One thread writes and one reads: <see cref="Write"/> converts into the ring
/// and waits while it is full, and <see cref="Read"/> copies out what the device takes. <see cref="End"/> zeroes it,
/// since it held what was said (DATA-19).
/// </summary>
internal sealed class SampleRing : IDisposable
{
    private readonly Lock _gate = new();
    private readonly short[] _samples;
    private readonly ManualResetEventSlim _space = new(true);
    private readonly ManualResetEventSlim _drained = new(true);
    private int _head;
    private int _count;
    private bool _ended;

    /// <param name="capacity">The samples it holds at most: a few hundred milliseconds at the stream's rate.</param>
    public SampleRing(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _samples = new short[capacity];
    }

    /// <summary>The samples waiting.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    /// <summary>Set while nothing is waiting and the device has played all it took, as <see cref="Settle"/> finds it.</summary>
    public WaitHandle Drained => _drained.WaitHandle;

    /// <summary>The ring's whole memory, for a test to see it zeroed.</summary>
    internal ReadOnlySpan<short> Memory => _samples;

    /// <summary>
    /// Converts <paramref name="samples"/>, between -1 and 1, into the ring after those written before, waiting while it
    /// is full. Once the stream has ended it takes nothing.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was cancelled while the ring was full.</exception>
    public void Write(ReadOnlySpan<float> samples, CancellationToken cancellation)
    {
        while (!samples.IsEmpty)
        {
            lock (_gate)
            {
                if (_ended)
                {
                    return;
                }

                var taken = Put(samples);
                if (taken > 0)
                {
                    _drained.Reset();
                }

                samples = samples[taken..];
                if (samples.IsEmpty)
                {
                    return;
                }

                // Reset under the lock, so that a read freeing space after this is never missed.
                _space.Reset();
            }

            _space.Wait(cancellation);
        }
    }

    /// <summary>Copies the oldest waiting samples into <paramref name="into"/>, as many as fit, and gives how many.</summary>
    public int Read(Span<short> into)
    {
        lock (_gate)
        {
            var count = Math.Min(into.Length, _count);
            var first = Math.Min(count, _samples.Length - _head);
            _samples.AsSpan(_head, first).CopyTo(into);
            _samples.AsSpan(0, count - first).CopyTo(into[first..]);
            _head = (_head + count) % _samples.Length;
            _count -= count;
            if (count > 0)
            {
                _space.Set();
            }

            return count;
        }
    }

    /// <summary>Marks the stream drained when nothing waits and <paramref name="devicePlaying"/> is false.</summary>
    public void Settle(bool devicePlaying)
    {
        lock (_gate)
        {
            if (_count == 0 && !devicePlaying)
            {
                _drained.Set();
            }
        }
    }

    /// <summary>
    /// Ends the stream: what waits is dropped, the ring zeroed (DATA-19), a write waiting returns, and the stream
    /// counts as drained, since it has nothing more to play.
    /// </summary>
    public void End()
    {
        lock (_gate)
        {
            _ended = true;
            Array.Clear(_samples);
            _head = 0;
            _count = 0;
            _space.Set();
            _drained.Set();
        }
    }

    public void Dispose()
    {
        _space.Dispose();
        _drained.Dispose();
    }

    /// <summary>Converts as many of <paramref name="samples"/> as there is room for, and gives how many.</summary>
    private int Put(ReadOnlySpan<float> samples)
    {
        var count = Math.Min(samples.Length, _samples.Length - _count);
        var tail = (_head + _count) % _samples.Length;
        for (var i = 0; i < count; i++)
        {
            _samples[tail] = (short)Math.Round(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            tail = tail + 1 == _samples.Length ? 0 : tail + 1;
        }

        _count += count;
        return count;
    }
}
