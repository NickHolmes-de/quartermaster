namespace Quartermaster.Voice.Llm;

/// <summary>
/// The ledger's queries, run by the executable from the same methods as the console report and returned as the
/// allow-list's records, so that <c>Quartermaster.Voice</c> needs no reference to the ledger and a test stands in for it
/// (docs/voice.md "The Ledger's Queries as Tools", "Where the Code Lives").
/// </summary>
public interface ILedgerQueries
{
    Task<EarningsResult> EarningsAsync(LedgerPeriod period, EarningsBy by, CancellationToken cancellation);

    /// <param name="activity">One of the four activities, or null for any.</param>
    Task<RecentRunsResult> RecentRunsAsync(int count, string? activity, CancellationToken cancellation);

    Task<RunningCostsResult> RunningCostsAsync(LedgerPeriod period, CancellationToken cancellation);

    Task<LedgerStatusResult> StatusAsync(CancellationToken cancellation);

    /// <param name="currentShip">Only the ship the player sits in; else every ship.</param>
    /// <param name="fromName">A place's name, matched as <see cref="LastVisitAsync"/>'s is: only the routes with an end there; null for any.</param>
    /// <param name="toName">Another, the same way; with both, only the routes between the two, either way.</param>
    Task<FuelRoutesResult> FuelRoutesAsync(bool currentShip, string? fromName, string? toName, CancellationToken cancellation);

    /// <summary>The fuel the next leg usually takes, for the ship, stop, target and fuel the game shows now.</summary>
    Task<UsualFuelResult> UsualFuelAsync(CancellationToken cancellation);

    /// <summary>
    /// The player's last visit to the place <paramref name="place"/> names, found in the store of places alone, and to
    /// every place under it; the ledger is searched only for the store's entity names for them, never for the text.
    /// </summary>
    /// <param name="place">The name as the player said it, at most 64 characters; used for the match alone.</param>
    Task<LastVisitResult> LastVisitAsync(string place, CancellationToken cancellation);

    /// <summary>Where the player paid running costs of a kind in a period, by stop: their own past payments.</summary>
    /// <param name="kind"><c>fuel</c>, <c>repair</c>, <c>ammunition</c>, or <c>any</c>.</param>
    /// <param name="place">A place's name, matched as <see cref="LastVisitAsync"/>'s is: only its stops and those under it; null for every stop.</param>
    Task<CostsByStopResult> CostsByStopAsync(LedgerPeriod period, string kind, string? place, CancellationToken cancellation);

    /// <summary>What the player's closed runs earned in a period, by the stop where their work ended or its planet or moon.</summary>
    /// <param name="byBody">By the planet or moon a stop is on or around; else by the stop.</param>
    /// <param name="place">A place's name, matched as <see cref="LastVisitAsync"/>'s is: only its stops and those under it; null for every place.</param>
    Task<EarningsByPlaceResult> EarningsByPlaceAsync(LedgerPeriod period, bool byBody, string? place, CancellationToken cancellation);

    /// <summary>The legs flown on a day, in order, with their stops and hydrogen used, and no time of day.</summary>
    /// <param name="yesterday">Yesterday, in the PC's local time; else today.</param>
    Task<DayRouteResult> DayRouteAsync(bool yesterday, CancellationToken cancellation);
}

/// <summary>
/// The queries of the player's store of places, run by the executable from <c>Quartermaster.Places</c> and returned as
/// the allow-list's records, so that <c>Quartermaster.Voice</c> needs no reference to the store and a test stands in for
/// it (docs/voice.md "The Places as Tools"). Where the player is comes from what the game shows, never from the LLM.
/// </summary>
public interface IPlaceQueries
{
    /// <param name="place">The name as the player said it, at most 64 characters; used for the match alone.</param>
    WhereIsResult WhereIs(string place);

    /// <param name="services">0 to 3 of <see cref="LlmTools.Services"/>, each a place must offer.</param>
    /// <param name="kind">One of <see cref="LlmTools.Kinds"/>, or null for any; with no service, it must be given.</param>
    /// <param name="near">A place's name to search around, at most 64 characters; null for where the player is.</param>
    NearestResult Nearest(IReadOnlyList<string> services, string? kind, string? near = null);

    /// <param name="first">The first place's name as the player said it (<c>from</c>), at most 64 characters; null for where the player is.</param>
    /// <param name="second">The second place's name as the player said it (<c>to</c>), at most 64 characters.</param>
    DistanceResult Distance(string? first, string second);

    /// <param name="body">The place's name as the player said it, at most 64 characters; used for the match alone.</param>
    /// <param name="kind">One of <see cref="LlmTools.Kinds"/>, or null for any.</param>
    /// <param name="service">One of <see cref="LlmTools.Services"/>, or null for any.</param>
    PlacesAtResult PlacesAt(string body, string? kind, string? service);

    /// <summary>Where the player is: the last jump's destination through the store, and the jurisdiction last entered.</summary>
    WhereAmIResult WhereAmI();
}

/// <summary>
/// What the game shows now, as the LLM's tools read it (docs/voice.md "The Game's Readings as Tools"): filled by the
/// executable from the same readings the callouts take, so that <c>Quartermaster.Voice</c> needs no reference to the
/// game-state layer and a test stands in for it.
/// </summary>
public interface IGameReadings
{
    /// <summary>How long the hydrogen lasts at the current burn, read at the moment asked.</summary>
    Task<EnduranceResult> HydrogenAsync(CancellationToken cancellation);

    /// <summary>The player's character now, each field with its figure and band, read at the moment asked.</summary>
    Task<PlayerStatusResult> PlayerStatusAsync(CancellationToken cancellation);

    /// <summary>The ship the player sits in now, each field with its state or figure, read at the moment asked.</summary>
    Task<ShipStatusResult> ShipStatusAsync(CancellationToken cancellation);

    /// <summary>
    /// What is out of its normal band in the player's and the ship's state now, for the state note (docs/voice.md "The
    /// State Note"), from the same readings and bands as the status tools: nothing with no stream, nothing of the ship
    /// with none seated, and nothing of a field whose band is unknown or not yet set; and the situation, by the same
    /// read, none with no stream.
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
