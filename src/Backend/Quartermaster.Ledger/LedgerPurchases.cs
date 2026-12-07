namespace Quartermaster.Ledger;

/// <summary>
/// A purchase from a <c>purchase</c> record, with its price worked out at load and never written (docs/ledger.md "A
/// Purchase's Price").
/// </summary>
/// <param name="Time">The record's time, the shop's confirmation.</param>
/// <param name="Session">The session it was made in.</param>
/// <param name="Shop">The shop's internal name; null when the line gave no valid one.</param>
/// <param name="Item">The item's class name; null when the line gave no valid one.</param>
/// <param name="Quantity">How many; null when the line gave no valid number.</param>
/// <param name="Price">
/// The whole purchase's price in aUEC, a positive figure: the debit beside it when one of the client price's readings
/// matches it; null when none does, and never the client price.
/// </param>
/// <param name="Context">The record's context.</param>
public sealed record LedgerPurchase(
    DateTimeOffset Time,
    DateTimeOffset? Session,
    string? Shop,
    string? Item,
    int? Quantity,
    long? Price,
    LedgerContext? Context);

/// <summary>
/// Works out each purchase's price, and the debit each claim took, from the records and the entries at each load, so
/// that a better rule recomputes the whole history (DATA-10). Claims take their debits first, so that a debit a claim
/// took is never a purchase's price (docs/ledger-runs.md "The Claim's Debit").
/// </summary>
public static class LedgerPurchases
{
    /// <summary>How long before a purchase's record its debit may come: the debit may come as the request goes.</summary>
    public static readonly TimeSpan PurchaseBefore = TimeSpan.FromSeconds(5);

    /// <summary>How long after a purchase's record its debit may come.</summary>
    public static readonly TimeSpan PurchaseAfter = TimeSpan.FromSeconds(10);

    /// <summary>How long before a claim's record its debit may come, as the fee may be charged as the request goes.</summary>
    public static readonly TimeSpan ClaimBefore = TimeSpan.FromSeconds(5);

    /// <summary>How long after a claim's record its debit may come.</summary>
    public static readonly TimeSpan ClaimAfter = TimeSpan.FromSeconds(30);

    /// <summary>How far a debit may be from a reading of the client price and still match it, since the game rounds.</summary>
    public const long Tolerance = 1;

    /// <summary>
    /// The largest client price whose whole purchase's reading is worked out, far above any price in the game, so that
    /// a price times a quantity can't overflow.
    /// </summary>
    private const decimal LargestPrice = 1_000_000_000_000m;

    /// <summary>Each purchase in the records, in time order, with its price or none, from the entries the records give.</summary>
    public static IReadOnlyList<LedgerPurchase> Derive(IReadOnlyList<LedgerRecord> records) => Derive(records, LedgerEntries.Derive(records));

    /// <summary>
    /// Each purchase in the records, in time order, with its price or none. Its debit is the first watched debit of its
    /// session from <see cref="PurchaseBefore"/> before it to <see cref="PurchaseAfter"/> after it that no claim and no
    /// earlier purchase took and that one reading of its client price matches, so that an unrelated debit beside it, as
    /// a fuel charge, doesn't stop a matching one after it.
    /// </summary>
    public static IReadOnlyList<LedgerPurchase> Derive(IReadOnlyList<LedgerRecord> records, IReadOnlyList<LedgerEntry> entries)
    {
        var debits = BySession(entries);
        var taken = new HashSet<LedgerEntry>(ReferenceEqualityComparer.Instance);
        foreach (var (_, debit) in ClaimDebits(records, debits))
        {
            taken.Add(debit);
        }

        var purchases = new List<LedgerPurchase>();
        foreach (var record in records.Where(record => record.Kind == LedgerKinds.Purchase).OrderBy(record => record.Time))
        {
            var debit = Beside(debits, record, PurchaseBefore, PurchaseAfter)
                .FirstOrDefault(entry => !taken.Contains(entry) && Matches(-entry.Amount, record.ClientPrice, record.Quantity));
            if (debit is not null)
            {
                taken.Add(debit);
            }

            purchases.Add(new LedgerPurchase(record.Time, record.Session, record.Shop, record.Item, record.Quantity, debit is null ? null : -debit.Amount, record.At));
        }

        return purchases;
    }

    /// <summary>
    /// Each <c>claim</c> record with the debit it took: the first watched debit of its session from
    /// <see cref="ClaimBefore"/> before it to <see cref="ClaimAfter"/> after it that no earlier claim took. Claims are
    /// paired in time order. A claim with no debit beside it is not in the result: it has no fee.
    /// </summary>
    public static IReadOnlyList<(LedgerRecord Claim, LedgerEntry Debit)> ClaimDebits(IReadOnlyList<LedgerRecord> records, IReadOnlyList<LedgerEntry> entries) =>
        ClaimDebits(records, BySession(entries));

    private static List<(LedgerRecord Claim, LedgerEntry Debit)> ClaimDebits(IReadOnlyList<LedgerRecord> records, Dictionary<DateTimeOffset, List<LedgerEntry>> debits)
    {
        var taken = new HashSet<LedgerEntry>(ReferenceEqualityComparer.Instance);
        var pairs = new List<(LedgerRecord Claim, LedgerEntry Debit)>();
        foreach (var claim in records.Where(record => record.Kind == LedgerKinds.Claim).OrderBy(record => record.Time))
        {
            if (Beside(debits, claim, ClaimBefore, ClaimAfter).FirstOrDefault(entry => !taken.Contains(entry)) is { } debit)
            {
                taken.Add(debit);
                pairs.Add((claim, debit));
            }
        }

        return pairs;
    }

    /// <summary>The watched debits, by session, each session's in time order, so that a window is read from its session's alone.</summary>
    private static Dictionary<DateTimeOffset, List<LedgerEntry>> BySession(IReadOnlyList<LedgerEntry> entries) =>
        entries
            .Where(entry => entry is { IsWatched: true, IsCredit: false, Session: not null })
            .GroupBy(entry => entry.Session!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(entry => entry.Time).ToList());

    /// <summary>The watched debits of the record's session within the window around its time, in time order.</summary>
    private static IEnumerable<LedgerEntry> Beside(Dictionary<DateTimeOffset, List<LedgerEntry>> debits, LedgerRecord record, TimeSpan before, TimeSpan after) =>
        record.Session is { } session && debits.TryGetValue(session, out var ofSession)
            ? ofSession.SkipWhile(entry => entry.Time < record.Time - before).TakeWhile(entry => entry.Time <= record.Time + after)
            : [];

    /// <summary>
    /// Whether a debit of <paramref name="amount"/> aUEC is the client price as the unit's or as the whole purchase's,
    /// each rounded to whole aUEC, within <see cref="Tolerance"/>. With a quantity of 1 the two are one.
    /// </summary>
    private static bool Matches(long amount, decimal? clientPrice, int? quantity)
    {
        // The parser keeps only a price of digits and a quantity above 0; a record changed by hand may hold anything.
        if (clientPrice is not { } price || price <= 0 || price > LargestPrice)
        {
            return false;
        }

        var unit = Math.Round(price, MidpointRounding.AwayFromZero);
        if (Math.Abs(amount - unit) <= Tolerance)
        {
            return true;
        }

        return quantity is { } count and > 0 && Math.Abs(amount - Math.Round(price * count, MidpointRounding.AwayFromZero)) <= Tolerance;
    }
}
