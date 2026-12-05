namespace Quartermaster.Voice.Llm;

/// <summary>
/// What the game shows now, as an exchange reads it at its start (docs/voice.md "The State Note"): filled by the
/// executable from the same readings and bands as <c>now</c>'s views, so that <c>Quartermaster.Voice</c> needs no
/// reference to the game-state layer and a test stands in for it.
/// </summary>
public interface IGameReadings
{
    /// <summary>
    /// What is out of its normal band in the player's and the ship's state now, for the state note, from the same
    /// readings and bands as <c>player_now</c> and <c>ship_now</c>: nothing with no stream, nothing of the ship with none
    /// seated, and nothing of a field whose band is unknown or not yet set; and the situation, by the same read, none with
    /// no stream.
    /// </summary>
    Task<StateNow> StateNoteAsync(CancellationToken cancellation);
}

/// <summary>
/// The hourly bound on exchanges with cloud services (CLOUD-7): at most 60 start in any 60 minutes. The start times are
/// kept in memory only, and an exchange counts once it starts, whether it ends in an answer or not.
/// </summary>
public sealed class ExchangeBudget(TimeProvider time)
{
    /// <summary>The most exchanges in <see cref="Window"/>.</summary>
    public const int Most = 60;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private readonly Lock _gate = new();
    private readonly Queue<DateTimeOffset> _starts = new();

    /// <summary>Counts an exchange that starts now; false, counting nothing, when the bound is reached.</summary>
    public bool TryStart()
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            while (_starts.Count > 0 && now - _starts.Peek() >= Window)
            {
                _starts.Dequeue();
            }

            if (_starts.Count >= Most)
            {
                return false;
            }

            _starts.Enqueue(now);
            return true;
        }
    }
}
