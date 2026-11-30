using System.Text.Json;
using Quartermaster.App;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.App;

/// <summary>
/// <c>hydrogen_at_this_burn</c> against made-up readings of the game. The ship's class is a marker past its maker's code,
/// so that only its spoken name may be sent (DATA-17).
/// </summary>
public sealed class ReadingQueriesTests
{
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
        var readings = new ReadingQueries(posted.Add, () => new HydrogenNow("MRKR_MARKERSHIP", true, false, 0.3, 12));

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
        var readings = new ReadingQueries(_ => { }, () => throw new InvalidOperationException());

        var asked = readings.HydrogenAsync(cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
    }
}
