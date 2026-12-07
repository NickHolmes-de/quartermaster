using Quartermaster.Ledger;
using Quartermaster.Reports;

namespace Quartermaster.Tests.Reports;

/// <summary>The report's table (docs/app-commands.md "The Console Commands").</summary>
public class ReportWriterTests
{
    private static string Table(params string[][] rows)
    {
        using var output = new StringWriter { NewLine = "\n" };
        ReportWriter.Table(output, "  ", rows);
        return output.ToString();
    }

    [Fact]
    public void Table_NoRows_PrintsNothing() => Assert.Equal(string.Empty, Table());

    [Fact]
    public void Table_PadsEachColumnToItsWidestCell() =>
        Assert.Equal("  a    b\n  ccc  d\n", Table(["a", "b"], ["ccc", "d"]));

    [Fact]
    public void Table_ACombiningCharacter_TakesNoColumnOfItsOwn()
    {
        // "e" and a combining acute accent: two UTF-16 units, one column, so the four columns are padded to five.
        var accented = "Cafe" + (char)0x0301;

        Assert.Equal($"  {accented}   x\n  Cafes  y\n", Table([accented, "x"], ["Cafes", "y"]));
    }

    [Fact]
    public void Table_AnEmptyColumn_IsLeftOut() =>
        Assert.Equal("  a  b\n", Table(["a", string.Empty, "b"]));

    [Fact]
    public void Write_ALossWithAClaim_ShowsWhatItCost_AndOneWithoutAsNotKnown()
    {
        var t0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var onFoot = new LedgerContext { Seat = "ON_FOOT" };
        IReadOnlyList<LedgerRecord> records =
        [
            new() { Kind = LedgerKinds.SessionStart, Time = t0, Session = t0 },
            new() { Kind = LedgerKinds.SessionInGame, Time = t0, Session = t0 },
            new() { Kind = LedgerKinds.Balance, Time = t0, Value = 10_000, At = onFoot, Session = t0 },
            new() { Kind = LedgerKinds.ShipLost, Time = t0.AddMinutes(10), ShipClass = "AEGS_Gladius", Session = t0 },
            new() { Kind = LedgerKinds.Claim, Time = t0.AddMinutes(11), Session = t0 },
            new() { Kind = LedgerKinds.Balance, Time = t0.AddMinutes(11).AddSeconds(5), Value = 8_000, At = onFoot, Session = t0 },
            new() { Kind = LedgerKinds.ShipLost, Time = t0.AddMinutes(20), ShipClass = "DRAK_Cutter", Session = t0 },
        ];
        using var output = new StringWriter { NewLine = "\n" };

        ReportWriter.Write(output, LedgerMeasures.Report(records, TimeZoneInfo.Utc), LedgerLegs.Report(records), new LedgerLoad(records, 0), TimeZoneInfo.Utc, t0.AddHours(1));

        Assert.Contains(
            "What losses cost, all time\n"
            + "  AEGS_Gladius  1 loss  claims 2,000 aUEC  0 contracts failed  cost 2,000 aUEC\n"
            + "  DRAK_Cutter   1 loss  no claim seen      0 contracts failed  cost not known\n",
            output.ToString(),
            StringComparison.Ordinal);
    }
}
