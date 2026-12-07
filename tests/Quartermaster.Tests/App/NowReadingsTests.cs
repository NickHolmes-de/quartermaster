using System.Text;
using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Game.GameLog;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Store.Queries;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// The views <c>player_now</c>, <c>ship_now</c> and <c>warnings_now</c> over the tables <see cref="NowAdapter"/> writes
/// from the readings, each checked against <see cref="ReadingQueries"/>' rounding and bands for the same readings, each
/// note and <c>unknown</c> included.
/// </summary>
public sealed class NowReadingsTests : IDisposable
{
    private const string ShipClass = "DRAK_Cutlass_Black";

    private readonly CrewStore _store = CrewStore.Open();
    private readonly QueryConnection _connection;
    private readonly StoreQueryTool _tool;

    public NowReadingsTests()
    {
        _connection = QueryViews.Open(_store.Databases);
        _tool = new StoreQueryTool(_connection);
    }

    public void Dispose()
    {
        _connection.Dispose();
        _store.Dispose();
    }

    private static readonly PlayerNow Player = new(0.824, 0.644, 0.184, 0.554, 36.94, 78.4, "no", -41.4, CrimeStat: 2);

    private static ShipNow Ship(string? light = null) => new(
        ShipClass, Power: "on", ShieldPower: "on", Gear: "deploying", Vtol: "off", Landed: false,
        [.. GameSignals.WarningKeys.Select(key => KeyValuePair.Create(key, (string?)(key switch { "shld" => "major", "cool" => "minor", var k when k == light => null, _ => "nominal" })))],
        Hydrogen: 0.404, Quantum: 0.5, Decoys: 11.6, Noise: 4, Hull: 0.912, Shields: 0.5);

    private static HydrogenNow Hydrogen(double? minutes = 23.4, bool pilot = true, bool landed = false, string? ship = ShipClass) =>
        new(ship, pilot, landed, 0.404, minutes);

    /// <summary>The columns and the one-row-or-more result of <c>SELECT *</c> from a view, as the query tool sends it.</summary>
    private (string[] Columns, List<string?[]> Rows) Read(NowReadings? readings, string view, DateTimeOffset time = default)
    {
        _store.Write(NowAdapter.Rows(new TripNow(null, false, null, null, null, null), places: null, records: null, readings, time: time));
        var run = _tool.Run($"SELECT * FROM {view}");
        Assert.Null(run.Refused);
        using var json = JsonDocument.Parse(run.Json);
        var columns = json.RootElement.GetProperty("columns").EnumerateArray().Select(c => c.GetString()!).ToArray();
        var rows = json.RootElement.GetProperty("rows").EnumerateArray()
            .Select(row => row.EnumerateArray().Select(v => v.GetString()).ToArray())
            .ToList();
        return (columns, rows);
    }

    [Theory]
    [InlineData(120.0, 0.824)]
    [InlineData(78.4, 0.824)]
    public void PlayerNow_GivesWhatPlayerStatusGives_FigureAndBandOfEachField(double heartRate, double health)
    {
        var player = Player with { HeartRate = heartRate, Health = health };

        var (columns, rows) = Read(new NowReadings(player, null, Hydrogen()), "player_now");

        var tool = ReadingQueries.Result(player);
        Assert.Equal(
            ["health_share", "health_band", "oxygen_share", "oxygen_band", "food_share", "food_band", "drink_share", "drink_band", "body_temperature",
             "body_temperature_band", "heart_rate", "heart_rate_band", "breathable", "outside_temperature", "crime_stat",
             "crime_stat_raised_minutes", "wound", "wound_minutes"],
            columns);
        Assert.Equal(
            [tool.Health!.Figure, tool.Health.Band, tool.Oxygen!.Figure, tool.Oxygen.Band, tool.Food!.Figure, tool.Food.Band, tool.Drink!.Figure, tool.Drink.Band,
             tool.BodyTemperature!.Figure, tool.BodyTemperature.Band, tool.HeartRate!.Figure, tool.HeartRate.Band, tool.Breathable!.Band,
             tool.OutsideTemperature!.Figure, tool.CrimeStat!.Figure, null, null, null],
            Assert.Single(rows));
        Assert.Equal(heartRate > 113 ? "high" : StatusBands.Normal, tool.HeartRate.Band);
    }

    [Fact]
    public void PlayerNow_AFieldTheLayerHoldsNoValueFor_IsUnknownAsItsBand_NeverAMissingRow()
    {
        var player = new PlayerNow(null, null, null, null, null, null, null, null, null);

        var (_, rows) = Read(new NowReadings(player, null, Hydrogen()), "player_now");

        var tool = ReadingQueries.Result(player);
        var row = Assert.Single(rows);
        Assert.Equal(
            [null, StatusBands.Unknown, null, StatusBands.Unknown, null, StatusBands.Unknown, null, StatusBands.Unknown, null, StatusBands.Unknown, null, StatusBands.Unknown, StatusBands.Unknown, null, null, null, null, null],
            row);
        Assert.All(new[] { tool.Health, tool.Oxygen, tool.Food, tool.Drink, tool.BodyTemperature, tool.HeartRate, tool.Breathable, tool.OutsideTemperature, tool.CrimeStat },
            field => Assert.Equal(StatusField.Unknown, field));
    }

    [Fact]
    public void PlayerNow_TheLogsMoments_AreTheMinutesSinceEach_AndTheWoundsWord()
    {
        var at = new DateTimeOffset(2026, 12, 7, 12, 30, 0, TimeSpan.Zero);
        var moments = new LogMomentsNow();
        moments.Take(new MarkerLine(GameLogKind.CrimeStatRaised, at.AddMinutes(-12)));
        moments.Take(new MarkerLine(GameLogKind.Incapacitated, at.AddMinutes(-2.5)));

        var (columns, rows) = Read(new NowReadings(Player, null, Hydrogen(), moments.Now), "player_now", at);

        Assert.Equal(["crime_stat_raised_minutes", "wound", "wound_minutes"], columns[^3..]);
        Assert.Equal(["12.0", "downed", "2.5"], Assert.Single(rows)[^3..]);
    }

    [Fact]
    public void PlayerNow_AMomentForgotten_IsNull()
    {
        var at = new DateTimeOffset(2026, 12, 7, 12, 30, 0, TimeSpan.Zero);
        var moments = new LogMomentsNow();
        moments.Take(new MarkerLine(GameLogKind.CrimeStatRaised, at.AddMinutes(-12)));
        moments.Take(new MarkerLine(GameLogKind.Bleeding, at.AddMinutes(-1)));

        moments.Take(new MarkerLine(GameLogKind.ClientSpawned, at));
        var (_, respawned) = Read(new NowReadings(Player, null, Hydrogen(), moments.Now), "player_now", at);
        moments.Take(new ServerLeft(at));
        var (_, left) = Read(new NowReadings(Player, null, Hydrogen(), moments.Now), "player_now", at);

        Assert.Equal(["12.0", null, null], Assert.Single(respawned)[^3..]);
        Assert.Equal([null, null, null], Assert.Single(left)[^3..]);
    }

    [Fact]
    public void PlayerNow_WithNoStream_HasNoRow_AsPlayerStatusGivesOnlyItsNote()
    {
        var (_, rows) = Read(new NowReadings(null, null, Hydrogen()), "player_now");

        Assert.Empty(rows);
        Assert.Equal(StatusBands.NoStreamNote, ReadingQueries.Result((PlayerNow?)null).Note);
    }

    [Fact]
    public void ShipNow_GivesWhatShipStatusAndHydrogenGive_AndWarningsNowEachLightLit()
    {
        var ship = Ship();
        var readings = new NowReadings(Player, ship, Hydrogen());

        var (columns, rows) = Read(readings, "ship_now");
        var (warningColumns, warnings) = Read(readings, "warnings_now");

        var tool = ReadingQueries.Result(ship);
        var lasts = ReadingQueries.Result(Hydrogen());
        Assert.Equal(
            ["ship", "power", "shield_power", "gear", "vtol", "landed", "hydrogen_share", "quantum_share", "hydrogen_lasts", "decoys", "noise",
             "hull_share", "hull_band", "shields_share", "shields_band", "warning_count", "warning_band"],
            columns);
        Assert.Equal(
            [(string?)tool.Ship, tool.Power!.Band, tool.ShieldPower!.Band, tool.Gear!.Band, tool.Vtol!.Band, tool.Landed!.Band, tool.Hydrogen!.Figure, tool.Quantum!.Figure,
             lasts.Lasts, tool.Decoys!.Figure, tool.Noise!.Figure, tool.Hull!.Figure, tool.Hull.Band, tool.Shields!.Figure, tool.Shields.Band, tool.Count, null],
            Assert.Single(rows));
        Assert.Equal(["light", "level"], warningColumns);
        Assert.Equal(tool.Warnings!.Select(w => new string?[] { w.Light, w.Level }), warnings);
        Assert.Equal([["shields", "major"], ["coolers", "minor"]], warnings.Select(w => w.ToArray()));
        Assert.Equal("2", tool.Count);
    }

    [Fact]
    public void ShipNow_ALightNotRead_IsUnknownAsItsBand_AsShipStatusGivesItsCountAsUnknown()
    {
        var ship = Ship(light: "wpn");

        var (_, rows) = Read(new NowReadings(Player, ship, Hydrogen()), "ship_now");

        var tool = ReadingQueries.Result(ship);
        Assert.Equal(StatusBands.Unknown, tool.Count);
        var row = Assert.Single(rows);
        Assert.Equal([null, StatusBands.Unknown], row[^2..]);
    }

    [Fact]
    public void ShipNow_AFieldNotKnown_IsUnknownAsItsBand_OrNullForAFigureWithNoBand()
    {
        var ship = Ship() with { Power = null, Gear = null, Hydrogen = null, Hull = null, Decoys = null };

        var (_, rows) = Read(new NowReadings(Player, ship, Hydrogen()), "ship_now");

        var tool = ReadingQueries.Result(ship);
        var row = Assert.Single(rows);
        Assert.Equal((tool.Power!.Band, tool.Gear!.Band, tool.Hull!.Band), (row[1], row[3], row[12]));
        Assert.Equal(StatusBands.Unknown, row[1]);
        Assert.Equal((null, null, null), (row[6], row[9], row[11]));
        Assert.Equal(StatusBands.Unknown, tool.Hydrogen!.Band);
    }

    [Theory]
    [InlineData(null, true, false, ReadingQueries.NoReadingNote)]
    [InlineData(10.0, false, false, ReadingQueries.NotPilotNote)]
    [InlineData(10.0, true, true, ReadingQueries.LandedNote)]
    [InlineData(95.0, true, false, null)]
    public void ShipNow_HydrogenLasts_IsTheToolsTimeOrItsNote(double? minutes, bool pilot, bool landed, string? note)
    {
        var hydrogen = Hydrogen(minutes, pilot, landed);

        var (_, rows) = Read(new NowReadings(Player, Ship(), hydrogen), "ship_now");

        var tool = ReadingQueries.Result(hydrogen);
        Assert.Equal(note, tool.Note);
        Assert.Equal(tool.Lasts ?? tool.Note, Assert.Single(rows)[8]);
        Assert.Equal(note is null ? "1.6 hours" : note, Assert.Single(rows)[8]);
    }

    [Fact]
    public void ShipNow_WithNoStreamOrNoShipSeated_HasNoRow_AndNoLights()
    {
        var (_, none) = Read(new NowReadings(Player, null, Hydrogen()), "ship_now");
        var (_, noLights) = Read(new NowReadings(Player, null, Hydrogen()), "warnings_now");
        var (_, unseated) = Read(new NowReadings(Player, new ShipNow(Ship: null), Hydrogen(ship: null)), "ship_now");
        var (_, unseatedLights) = Read(new NowReadings(Player, new ShipNow(Ship: null), Hydrogen(ship: null)), "warnings_now");

        Assert.Empty(none);
        Assert.Empty(noLights);
        Assert.Empty(unseated);
        Assert.Empty(unseatedLights);
        Assert.Equal(StatusBands.NoStreamNote, ReadingQueries.Result((ShipNow?)null).Note);
        Assert.Equal(ReadingQueries.NoShipNote, ReadingQueries.Result(new ShipNow(Ship: null)).Note);
    }

    [Fact]
    public void Readings_NoneRead_GiveNoRowOfAnyOfThem()
    {
        foreach (var view in new[] { "player_now", "ship_now", "warnings_now" })
        {
            Assert.Empty(Read(null, view).Rows);
        }
    }

    [Fact]
    public async Task StoreFill_WritesTheReadingsBeforeEachQuery_AsTheyAreThen()
    {
        var player = Player;
        using var fill = new StoreFill(
            CrewStore.Open(),
            _ => Task.FromResult<IReadOnlyList<LedgerRecord>>([]),
            () => new FileStamp(0, default),
            TimeZoneInfo.Utc,
            () => null,
            () => new TripNow(null, false, null, null, null, null),
            action => action(),
            readings: () => new NowReadings(player, null, Hydrogen()));
        using var connection = QueryViews.Open(fill.Databases);
        var tool = new StoreQueryTool(connection);

        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        var first = tool.Run("SELECT health_share FROM player_now");
        player = Player with { Health = 0.3 };
        await fill.BeforeQueryAsync(TestContext.Current.CancellationToken);
        var second = tool.Run("SELECT health_share FROM player_now");

        Assert.Contains("82%", Encoding.UTF8.GetString(first.Json.Span), StringComparison.Ordinal);
        Assert.Contains("30%", Encoding.UTF8.GetString(second.Json.Span), StringComparison.Ordinal);
    }
}
