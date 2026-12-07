using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>A purchase's price and a claim's debit, worked out at load (docs/ledger.md "A Purchase's Price", docs/ledger-runs.md "The Claim's Debit").</summary>
public class LedgerPurchasesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Session = T0;

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    /// <summary>A session's start and a first balance, from which each later balance is an entry.</summary>
    private static List<LedgerRecord> Start(long balance = 10_000) =>
    [
        new() { Kind = LedgerKinds.SessionStart, Time = Session, Session = Session },
        new() { Kind = LedgerKinds.Balance, Time = At(1), Session = Session, Value = balance },
    ];

    private static LedgerRecord Balance(double seconds, long value) =>
        new() { Kind = LedgerKinds.Balance, Time = At(seconds), Session = Session, Value = value };

    private static LedgerRecord Purchase(double seconds, decimal? clientPrice, int? quantity = 1, string item = "example_item") =>
        new() { Kind = LedgerKinds.Purchase, Time = At(seconds), Session = Session, Shop = "Example_Shop", Item = item, Quantity = quantity, ClientPrice = clientPrice };

    private static LedgerRecord Claim(double seconds) => new() { Kind = LedgerKinds.Claim, Time = At(seconds), Session = Session };

    private static IReadOnlyList<LedgerRecord> Ordered(List<LedgerRecord> records) => [.. records.OrderBy(record => record.Time)];

    [Theory]
    [InlineData(250.0, 4, 1000)]
    [InlineData(1000.0, 4, 1000)]
    [InlineData(999.6, 1, 1000)]
    [InlineData(250.4, 4, 1001)]
    public void Derive_ADebitThatOneReadingMatches_IsThePurchasesPrice(double clientPrice, int quantity, long debit)
    {
        var records = Start();
        records.Add(Purchase(10, (decimal)clientPrice, quantity));
        records.Add(Balance(11, 10_000 - debit));

        var purchase = Assert.Single(LedgerPurchases.Derive(Ordered(records)));

        Assert.Equal(debit, purchase.Price);
        Assert.Equal(("Example_Shop", "example_item", quantity), (purchase.Shop, purchase.Item, purchase.Quantity));
    }

    [Fact]
    public void Derive_APurchaseWithNoBalanceChange_HasNoPrice()
    {
        var records = Start();
        records.Add(Purchase(10, 250m));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(-250)]
    public void Derive_ABalanceChangeThatNoReadingMatchesOrACredit_GivesNoPrice(long change)
    {
        var records = Start();
        records.Add(Purchase(10, 250m, 1));
        records.Add(Balance(11, 10_000 - change));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Theory]
    [InlineData(5.0, true)]
    [InlineData(20.0, true)]
    [InlineData(4.9, false)]
    [InlineData(20.1, false)]
    public void Derive_ADebitOnlyWithinTheWindow_IsThePrice(double debitAt, bool priced)
    {
        var records = Start();
        records.Add(Purchase(10, 250m));
        records.Add(Balance(debitAt, 9_750));

        Assert.Equal(priced ? 250 : null, Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Fact]
    public void Derive_AnUnrelatedDebitFirst_LeavesTheMatchingOneAfterIt()
    {
        var records = Start();
        records.Add(Purchase(10, 250m));
        records.Add(Balance(10.5, 9_900));
        records.Add(Balance(11, 9_650));

        Assert.Equal(250, Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Fact]
    public void Derive_TwoPurchasesOfOnePrice_TakeADebitEach_InTimeOrder()
    {
        var records = Start();
        records.Add(Purchase(10, 250m, item: "first"));
        records.Add(Purchase(12, 250m, item: "second"));
        records.Add(Balance(11, 9_750));

        var purchases = LedgerPurchases.Derive(Ordered(records));

        Assert.Equal([250, null], purchases.Select(purchase => purchase.Price));
        Assert.Equal(["first", "second"], purchases.Select(purchase => purchase.Item));
    }

    [Fact]
    public void Derive_ADebitAClaimTook_IsNoPurchasesPrice()
    {
        var records = Start();
        records.Add(Claim(9));
        records.Add(Purchase(10, 250m));
        records.Add(Balance(11, 9_750));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Fact]
    public void Derive_AWatchedDebitOfAnotherSession_IsNoPrice()
    {
        var other = At(9);
        var records = Start();
        records.Add(new() { Kind = LedgerKinds.Balance, Time = At(11), Session = other, Value = 9_750 });
        records.Add(Purchase(10, 250m));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Theory]
    [InlineData(-250.0, 1)]
    [InlineData(0.0, 1)]
    [InlineData(-1e20, 10)]
    public void Derive_AClientPriceAtOrBelow0_MatchesNothingAndThrowsNothing(double clientPrice, int quantity)
    {
        var records = Start();
        records.Add(Purchase(10, (decimal)clientPrice, quantity));
        records.Add(Balance(11, 9_750));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Fact]
    public void Derive_AnUnwatchedDebit_IsNoPrice()
    {
        var records = Start();
        records.Add(new() { Kind = LedgerKinds.AppStop, Time = At(5), Session = Session });
        records.Add(new() { Kind = LedgerKinds.AppStart, Time = At(9), Session = Session });
        records.Add(Purchase(10, 250m));
        records.Add(Balance(11, 9_750));

        Assert.Null(Assert.Single(LedgerPurchases.Derive(Ordered(records))).Price);
    }

    [Fact]
    public void Derive_AClientPriceOrQuantityMissing_MatchesOnlyWhatIsKnown()
    {
        var records = Start();
        records.Add(Purchase(10, null));
        records.Add(Purchase(20, 250m, quantity: null));
        records.Add(Balance(11, 9_750));
        records.Add(Balance(21, 9_500));

        Assert.Equal([null, 250], LedgerPurchases.Derive(Ordered(records)).Select(purchase => purchase.Price));
    }

    [Fact]
    public void ClaimDebits_TheFirstDebitBesideEachClaim_InTimeOrder()
    {
        var records = Start();
        records.Add(Claim(10));
        records.Add(Claim(12));
        records.Add(Balance(8, 9_000));
        records.Add(Balance(30, 8_500));
        records.Add(Balance(50, 8_000));

        var debits = LedgerPurchases.ClaimDebits(Ordered(records), LedgerEntriesOf(Ordered(records)));

        Assert.Equal([(At(10), -1_000L), (At(12), -500L)], debits.Select(pair => (pair.Claim.Time, pair.Debit.Amount)));
    }

    [Fact]
    public void ClaimDebits_TwoClaimsAtOneTime_TakeADebitEach()
    {
        var records = Start();
        records.Add(Claim(10));
        records.Add(Claim(10));
        records.Add(Balance(11, 9_000));
        records.Add(Balance(12, 8_500));

        Assert.Equal([-1_000L, -500L], LedgerPurchases.ClaimDebits(Ordered(records), LedgerEntriesOf(Ordered(records))).Select(pair => pair.Debit.Amount));
    }

    [Fact]
    public void ClaimDebits_AClaimWithNoDebitBesideIt_HasNoFee()
    {
        var records = Start();
        records.Add(Claim(10));
        records.Add(Balance(41, 9_000));

        Assert.Empty(LedgerPurchases.ClaimDebits(Ordered(records), LedgerEntriesOf(Ordered(records))));
    }

    private static IReadOnlyList<LedgerEntry> LedgerEntriesOf(IReadOnlyList<LedgerRecord> records) => LedgerEntries.Derive(records);
}
