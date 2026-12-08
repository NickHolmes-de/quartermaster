using Mags.Labelling;
using Mags.Ledger;
using Mags.Protocol;

namespace Mags.Tests.Labelling;

/// <summary>The report window's list of unplaced entries (docs/ledger-runs.md "The Question").</summary>
public sealed class UnplacedListingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly LedgerContext OnFoot = new() { Seat = "ON_FOOT", Armistice = "inside", Monitored = "inside" };
    private static readonly LedgerContext OnThePad = new() { Seat = "SEATED", Role = "PILOT", Ship = "AEGS_Example", Landed = true, Armistice = "inside" };

    private static LedgerRecord Balance(int minute, long value, LedgerContext at) =>
        new() { Kind = LedgerKinds.Balance, Time = T0.AddMinutes(minute), Value = value, At = at, Session = T0 };

    private static List<LedgerRecord> Session(params LedgerRecord[] balances) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = T0, Session = T0 },
        new() { Kind = LedgerKinds.SessionInGame, Time = T0, Session = T0 },
        .. balances,
    ];

    /// <summary>Three purchases and a sale on foot: two kinds, the debits first, as the kind with the most entries.</summary>
    private static List<LedgerRecord> MiningTrip() =>
        Session(Balance(0, 100_000, OnFoot), Balance(1, 99_000, OnFoot), Balance(2, 98_500, OnFoot), Balance(3, 98_000, OnFoot), Balance(4, 138_000, OnFoot));

    [Fact]
    public void Of_ListsEachKindWithTheMostEntriesFirst_AndGivesEveryKindAndEntryAnId()
    {
        var (list, targets) = UnplacedListing.Of(MiningTrip(), TimeZoneInfo.Utc, listing: 7);

        Assert.Equal(7, list.Listing);
        Assert.Equal([3, 1], list.Kinds.Select(kind => kind.Entries.Count));
        Assert.False(list.Kinds[0].Credit);
        Assert.Equal("a debit, on foot, inside an armistice zone, in monitored space", list.Kinds[0].Words);
        Assert.StartsWith("2026-01-01 12:01  -1,000 aUEC", list.Kinds[0].Entries[0].Text, StringComparison.Ordinal);

        // Each ID stands for one thing, and each offers its kind's answers.
        var ids = list.Kinds.SelectMany(kind => kind.Entries.Select(entry => entry.Id).Prepend(kind.Id)).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(LabelChoices.Debit, targets[list.Kinds[0].Id].Choices);
        Assert.Equal(LabelChoices.Credit, targets[list.Kinds[1].Entries[0].Id].Choices);
        Assert.Empty(list.Stops);
        Assert.Equal(0, list.LeftOut);
    }

    [Fact]
    public void Of_TheRunningCostsOfUnknownKind_AreListedByStop_EachChargeOfferedTheRunningKinds()
    {
        var (list, targets) = UnplacedListing.Of(
            Session(Balance(0, 100_000, OnThePad), Balance(1, 99_400, OnThePad), Balance(2, 98_000, OnThePad), Balance(60, 90_000, OnThePad)),
            TimeZoneInfo.Utc,
            listing: 1);

        Assert.Equal([2, 1], list.Stops.Select(stop => stop.Charges.Count));
        Assert.Contains("AEGS_Example", list.Stops[0].Words, StringComparison.Ordinal);
        Assert.Equal(LabelChoices.Charge, targets[list.Stops[0].Charges[0].Id].Choices);
    }

    [Fact]
    public void Of_AKindLabelled_IsNoLongerListed()
    {
        var records = MiningTrip();
        var (list, targets) = UnplacedListing.Of(records, TimeZoneInfo.Utc, listing: 1);

        records.Add(targets[list.Kinds[0].Id].Label(T0.AddDays(1), LabelChoice.MiningCost));
        var (again, _) = UnplacedListing.Of(records, TimeZoneInfo.Utc, listing: 2);

        Assert.True(Assert.Single(again.Kinds).Credit);
    }

    [Fact]
    public void Fit_AListOverTheBound_KeepsItsFirstEntries_LeavesOutAKindCutWhole_AndCountsTheRest()
    {
        var (list, _) = UnplacedListing.Of(MiningTrip(), TimeZoneInfo.Utc, listing: 1);
        var bound = MessageLength.Of(list with { Kinds = [list.Kinds[0] with { Entries = [.. list.Kinds[0].Entries.Take(2)] }], LeftOut = 2 });

        var fitted = UnplacedListing.Fit(list, bound);

        Assert.Equal(2, Assert.Single(fitted.Kinds).Entries.Count);
        Assert.Equal(2, fitted.LeftOut);
        Assert.True(MessageLength.Of(fitted) <= bound);
    }
}
