using Quartermaster.App;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Tests.Places;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// <c>last_visit</c> against made-up legs and a made-up store. Every field the allow-list does not name carries a
/// marker value, and no result may hold one, nor a stop's entity name (DATA-17).
/// </summary>
public sealed class LedgerQueriesVisitTests
{
    private const string Ship = "DRAK_Cutlass_Black";

    private static readonly DateTimeOffset T0 = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly List<LedgerRecord> _records = [new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0, Channel = "MARKERCHANNEL", Build = "MARKERBUILD" }];
    private PlaceIndex? _index = TestPlaces.Index();

    private LedgerQueries Queries => new(
        _ => Task.FromResult<IReadOnlyList<LedgerRecord>>(_records),
        TimeZoneInfo.Utc,
        new FixedTime(T0.AddDays(3)),
        () => new TripNow(null, false, null, null, null, null),
        null,
        () => _index);

    [Fact]
    public async Task LastVisit_APlaceAndThePlacesUnderIt_GivesTheLastArrivalItsDateAndTheVisits()
    {
        Jump(0, "lowport_all-001");
        Jump(60, "OOC_Kesh_Gateway", "ANVL_Example");
        Jump(120, "halden_point");

        var result = await Queries.LastVisitAsync("Ostrin 2", TestContext.Current.CancellationToken);

        Assert.Equal(("Ostrin II", "Ostrin", "2026-11-20", "3", "Example", "2", (string?)null), (result.Place, result.System, result.Date, result.DaysAgo, result.Ship, result.Visits, result.Note));
        NoMarker(System.Text.Json.JsonSerializer.Serialize(result, LlmJson.Default.LastVisitResult));
    }

    [Fact]
    public async Task LastVisit_APlaceNeverVisited_SaysSo()
    {
        Jump(0, "lowport_all-001");

        var result = await Queries.LastVisitAsync("Halden Point", TestContext.Current.CancellationToken);

        Assert.Equal(("Halden Point", "0", LedgerQueries.NeverVisitedNote), (result.Place, result.Visits, result.Note));
        Assert.Null(result.Date);
    }

    [Fact]
    public async Task LastVisit_ANameTheStoreLacks_NeverSearchesTheLedger_AndNoStoreSaysSo()
    {
        Jump(0, "Zzyzx Qwerty");

        var unknown = await Queries.LastVisitAsync("Zzyzx Qwerty", TestContext.Current.CancellationToken);
        _index = null;
        var noStore = await Queries.LastVisitAsync("Lowport", TestContext.Current.CancellationToken);

        Assert.Equal((null, PlaceQueries.NoSuchPlaceNote), (unknown.Place, unknown.Note));
        Assert.Equal(PlaceQueries.NoPlaceDataNote, noStore.Note);
    }

    [Fact]
    public void Visits_ALegCutShort_IsNoVisit_AndNamesAreComparedWithCaseIgnored()
    {
        Jump(0, "LOWPORT_ALL-001");
        _records.AddRange(
        [
            Record(LedgerKinds.Landing, 200, Seated(landed: false, Ship)),
            Record(LedgerKinds.Quantum, 201, Seated(landed: false, Ship, "halden_point"), QuantumStates.Targeted),
            Record(LedgerKinds.SessionEnd, 202, null),
        ]);

        Assert.Equal(1, LedgerLegs.Visits(_records, ["lowport_all-001"])?.Visits);
        Assert.Null(LedgerLegs.Visits(_records, ["halden_point"]));
    }

    /// <summary>A departure from a pad, a jump to <paramref name="destination"/> and a landing there.</summary>
    private void Jump(double start, string destination, string ship = Ship) => _records.AddRange(
    [
        Record(LedgerKinds.Landing, start, Seated(landed: false, ship)),
        Record(LedgerKinds.Quantum, start + 1, Seated(landed: false, ship, destination), QuantumStates.Targeted),
        Record(LedgerKinds.Quantum, start + 2, Seated(landed: false, ship, destination), QuantumStates.Arrived),
        Record(LedgerKinds.Landing, start + 5, Seated(landed: true, ship)),
    ]);

    private static LedgerContext Seated(bool landed, string ship, string? destination = null) =>
        new() { Seat = Seats.Seated, Role = CrewRoles.Pilot, Ship = ship, Landed = landed, Power = true, Hydrogen = 0.5, Destination = destination, Armistice = "MARKERZONE" };

    private static LedgerRecord Record(string kind, double minutes, LedgerContext? at, string? state = null) =>
        new() { Kind = kind, Time = T0.AddMinutes(minutes), Game = "LIVE 4.10.0.1", Session = T0, At = at, State = state };

    private static void NoMarker(string json)
    {
        Assert.DoesNotContain("MARKER", json, StringComparison.Ordinal);
        Assert.DoesNotContain("lowport_all", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OOC_", json, StringComparison.Ordinal);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
