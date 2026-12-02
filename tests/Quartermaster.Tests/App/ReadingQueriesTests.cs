using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Game.Telemetry.Decoding;
using Quartermaster.GameState;
using Quartermaster.Logging;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// <c>hydrogen_at_this_burn</c> and <c>player_status</c> against made-up readings of the game. The ship's class is a
/// marker past its maker's code, and the readings the tools don't send carry marker values, so that only what the
/// allow-list names may be sent (DATA-17).
/// </summary>
public sealed class ReadingQueriesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(23.4, "23 minutes")]
    [InlineData(0.5, "under a minute")]
    [InlineData(1.2, "1 minute")]
    [InlineData(90.2, "90 minutes")]
    [InlineData(150, "2.5 hours")]
    public void Result_AReading_GivesTheTimeItLastsRoundedAsSpoken(double minutes, string lasts)
    {
        var result = ReadingQueries.Result(new HydrogenNow("DRAK_Cutlass_Black", Pilot: true, Landed: false, InTank: 0.404, MinutesLeft: minutes));

        Assert.Equal(("Cutlass Black", "40%", lasts, (string?)null), (result.Ship, result.InTank, result.Lasts, result.Note));
    }

    [Theory]
    [InlineData(null, true, false, 10.0, ReadingQueries.NoShipNote)]
    [InlineData("DRAK_Cutlass_Black", false, false, 10.0, ReadingQueries.NotPilotNote)]
    [InlineData("DRAK_Cutlass_Black", true, true, 10.0, ReadingQueries.LandedNote)]
    [InlineData("DRAK_Cutlass_Black", true, false, null, ReadingQueries.NoReadingNote)]
    public void Result_NoTimeToGive_SaysWhy(string? ship, bool pilot, bool landed, double? minutes, string note)
    {
        var result = ReadingQueries.Result(new HydrogenNow(ship, pilot, landed, 0.5, minutes));

        Assert.Equal(note, result.Note);
        Assert.Null(result.Lasts);
    }

    [Fact]
    public async Task Hydrogen_IsReadOnTheDispatcher_WhenAsked()
    {
        var posted = new List<Action>();
        var readings = new ReadingQueries(posted.Add, () => new HydrogenNow("MRKR_MARKERSHIP", true, false, 0.3, 12), () => null);

        var asked = readings.HydrogenAsync(TestContext.Current.CancellationToken);
        Assert.False(asked.IsCompleted);
        Assert.Single(posted)();
        var result = await asked;

        Assert.Equal("12 minutes", result.Lasts);
        Assert.Equal("MARKERSHIP", result.Ship);
        Assert.DoesNotContain("MRKR", JsonSerializer.Serialize(result, LlmJson.Default.EnduranceResult), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hydrogen_ADispatcherThatNeverRuns_IsCancelledWithTheExchange()
    {
        using var cancel = new CancellationTokenSource();
        var readings = new ReadingQueries(_ => { }, () => throw new InvalidOperationException(), () => null);

        var asked = readings.HydrogenAsync(cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
    }

    [Fact]
    public async Task PlayerStatus_IsReadOnTheDispatcher_WhenAsked()
    {
        var posted = new List<Action>();
        var readings = new ReadingQueries(posted.Add, () => throw new InvalidOperationException(), () => null);

        var asked = readings.PlayerStatusAsync(TestContext.Current.CancellationToken);
        Assert.False(asked.IsCompleted);
        Assert.Single(posted)();

        Assert.Equal(StatusBands.NoStreamNote, (await asked).Note);
    }

    [Fact]
    public void PlayerStatus_FromTheLayer_GivesEachFieldRounded_WithItsBand_AndSendsNothingElse()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.823456);
        Publish(layer, GameReadings.Oxygen, 0.641234);
        Publish(layer, GameReadings.Hunger, 0.183456);
        Publish(layer, GameReadings.Thirst, 0.552345);
        Publish(layer, GameReadings.BodyTemperature, 36.93456);
        Publish(layer, GameReadings.HeartRate, 131.23456);
        Publish(layer, GameReadings.ExternalTemperature, -41.23456);
        Publish(layer, GameReadings.CrimeStat, 2);
        layer.Publish(GameSignals.Breathable, "no", SignalSource.Telemetry, T0);

        // Markers in what player_status does not send.
        Publish(layer, GameReadings.Speed, 987654.321);
        Publish(layer, GameReadings.Balance, 876543.21);
        Publish(layer, GameReadings.HydrogenFuel, 0.765432);

        var result = ReadingQueries.Result(PlayerNow.From(layer, T0, T0.AddSeconds(1)));

        Assert.Equal(new StatusField("82%", null), result.Health);
        Assert.Equal(new StatusField("64%", null), result.Oxygen);
        Assert.Equal(new StatusField("18%", null), result.Food);
        Assert.Equal(new StatusField("55%", null), result.Drink);
        Assert.Equal(new StatusField("36.9 degrees", null), result.BodyTemperature);
        Assert.Equal(new StatusField("131 beats a minute", "high"), result.HeartRate);
        Assert.Equal(new StatusField(null, "no"), result.Breathable);
        Assert.Equal(new StatusField("-41 degrees", null), result.OutsideTemperature);
        Assert.Equal(new StatusField("2", null), result.CrimeStat);
        Assert.Null(result.Note);

        var json = JsonSerializer.Serialize(result, LlmJson.Default.PlayerStatusResult);
        Assert.All(["987", "876", "765", "3456", "2345", "1234"], marker => Assert.DoesNotContain(marker, json, StringComparison.Ordinal));
    }

    [Fact]
    public void PlayerStatus_ANormalHeartRate_IsNormal()
    {
        var layer = Layer();
        Publish(layer, GameReadings.HeartRate, 72);

        Assert.Equal(new StatusField("72 beats a minute", "normal"), ReadingQueries.Result(PlayerNow.From(layer, T0, T0)).HeartRate);
    }

    [Fact]
    public void PlayerStatus_AFieldTheLayerHoldsNoValueFor_IsUnknown()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.9);

        var result = ReadingQueries.Result(PlayerNow.From(layer, T0, T0));

        Assert.Equal(new StatusField("90%", null), result.Health);
        Assert.All(
            [result.Oxygen, result.Food, result.Drink, result.BodyTemperature, result.HeartRate, result.Breathable, result.OutsideTemperature, result.CrimeStat],
            field => Assert.Equal(StatusField.Unknown, field));
        Assert.Contains("\"crime_stat\":{\"band\":\"unknown\"}", JsonSerializer.Serialize(result, LlmJson.Default.PlayerStatusResult), StringComparison.Ordinal);
    }

    [Fact]
    public void PlayerStatus_ASignalNotShownByTelemetry_IsUnknown()
    {
        var layer = Layer();
        layer.Publish(GameSignals.Breathable, "yes", SignalSource.Assumed, T0);

        Assert.Equal(StatusField.Unknown, ReadingQueries.Result(PlayerNow.From(layer, T0, T0)).Breathable);
    }

    [Fact]
    public void PlayerStatus_NoFrameYet_OrNoneForTwoSeconds_IsNoStream_WithNoField()
    {
        var layer = Layer();
        Publish(layer, GameReadings.Health, 0.9);

        Assert.Null(PlayerNow.From(layer, lastFrame: null, T0));
        Assert.Null(PlayerNow.From(layer, T0, T0 + TelemetryFeed.StalledAfter + TimeSpan.FromMilliseconds(1)));
        Assert.NotNull(PlayerNow.From(layer, T0, T0 + TelemetryFeed.StalledAfter));

        var json = JsonSerializer.Serialize(ReadingQueries.Result((PlayerNow?)null), LlmJson.Default.PlayerStatusResult);
        Assert.Equal("{\"note\":\"no stream\"}", json);
    }

    private static GameStateLayer Layer() =>
        new(GameSignals.All, new AppLog(new StringWriter(), TimeProvider.System, profile: null), GameReadings.All);

    private static void Publish(GameStateLayer layer, string id, double value) => layer.PublishReading(id, value, T0);
}
