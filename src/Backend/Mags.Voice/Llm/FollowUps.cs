namespace Mags.Voice.Llm;

/// <summary>
/// The player's words of the last two exchanges that ended in an answer, held in memory alone and sent before the next
/// question's words, so that a follow-up ("and last month?") is understood (docs/voice-llm.md "One Exchange", DATA-31).
/// It holds the words alone, never a query's result, a tool's input or an answer, since either may hold text from the
/// game and would stop a command under GAME-16. It drops them five minutes after the last exchange ended, on a timer so
/// that they are not held past it, and at <see cref="Forget"/>, which the shutdown calls.
/// </summary>
public sealed class FollowUps(TimeProvider time) : IDisposable
{
    /// <summary>The most exchanges whose words are held.</summary>
    public const int Most = 2;

    /// <summary>How long after the last exchange ended the words are dropped.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly List<string> _words = [];
    private ITimer? _timer;
    private long _endedAt;
    private long _endings;
    private bool _forgotten;

    /// <summary>The words held, oldest first; empty when none or once five quiet minutes have passed.</summary>
    public IReadOnlyList<string> Earlier()
    {
        lock (_gate)
        {
            // The timer drops them; this holds the bound should it fire late.
            if (_words.Count > 0 && time.GetElapsedTime(_endedAt) >= Quiet)
            {
                DropLocked();
            }

            return [.. _words];
        }
    }

    /// <summary>
    /// An exchange ended: its words are held when it ended in an answer, as the newest of at most two, and the five
    /// minutes start again from now, whatever its ending.
    /// </summary>
    public void Ended(string words, bool answered)
    {
        ArgumentNullException.ThrowIfNull(words);
        lock (_gate)
        {
            if (_forgotten)
            {
                return;
            }

            if (answered)
            {
                _words.Add(words);
                if (_words.Count > Most)
                {
                    _words.RemoveAt(0);
                }
            }

            if (_words.Count == 0)
            {
                return;
            }

            _endedAt = time.GetTimestamp();
            _timer?.Dispose();
            var ending = ++_endings;
            _timer = time.CreateTimer(_ => Drop(ending), null, Quiet, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Drops the words for good, at the shutdown: none is held after it.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _forgotten = true;
            DropLocked();
        }
    }

    public void Dispose() => Forget();

    /// <summary>
    /// The timer of <paramref name="ending"/> fired: the words are dropped unless a later exchange has ended since, whose
    /// own timer then holds them, so that a callback already under way as its timer was replaced drops nothing.
    /// </summary>
    private void Drop(long ending)
    {
        lock (_gate)
        {
            if (ending == _endings)
            {
                DropLocked();
            }
        }
    }

    private void DropLocked()
    {
        _words.Clear();
        _timer?.Dispose();
        _timer = null;
    }
}
