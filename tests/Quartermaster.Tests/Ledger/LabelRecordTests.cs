using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public class LabelRecordTests
{
    private static readonly DateTimeOffset Made = new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.FromHours(1)).AddTicks(12_345);

    [Fact]
    public void ToLedgerTime_IsUtcToTheMillisecond()
    {
        var time = LedgerRecord.ToLedgerTime(Made.AddMilliseconds(7));

        Assert.Equal(TimeSpan.Zero, time.Offset);
        Assert.Equal(new DateTimeOffset(2026, 11, 28, 17, 0, 0, 8, TimeSpan.Zero), time);
    }

    [Fact]
    public void Label_ForAnEntry_HoldsTheEntrysTimeAndAmountAndTheAnswer()
    {
        var entryTime = new DateTimeOffset(2026, 11, 28, 16, 0, 0, TimeSpan.Zero);
        var entry = new LedgerEntry(entryTime, entryTime.AddSeconds(-5), -250, IsWatched: true, null, null, null);

        var label = LedgerRecord.Label(Made, new LabelAnswer(LabelPlaces.Running, Cost: RunningCosts.Fuel), entry);

        Assert.Equal(LedgerKinds.Label, label.Kind);
        Assert.Equal(LedgerRecord.ToLedgerTime(Made), label.Time);
        Assert.Equal(LabelFor.Entry, label.For);
        Assert.Equal(entryTime, label.Entry);
        Assert.Equal(-250, label.Amount);
        Assert.Null(label.Match);
        Assert.Equal(LabelPlaces.Running, label.Place);
        Assert.Equal(RunningCosts.Fuel, label.Cost);
        Assert.Null(label.Activity);
    }

    [Fact]
    public void Label_ForAKind_HoldsTheKindsFieldsAndTheAnswer()
    {
        var kind = new EntryKind(Credit: true, "ON_FOOT", null, Landed: true, "inside", null, null);

        var label = LedgerRecord.Label(Made, new LabelAnswer(LabelPlaces.Run, Activities.Trade, RunParts.Earning), kind);

        Assert.Equal(LabelFor.Kind, label.For);
        Assert.Null(label.Entry);
        Assert.Null(label.Amount);
        Assert.Equal(kind, EntryKind.Of(label.Match!));
        Assert.Equal(Activities.Trade, label.Activity);
        Assert.Equal(RunParts.Earning, label.Part);
    }
}
