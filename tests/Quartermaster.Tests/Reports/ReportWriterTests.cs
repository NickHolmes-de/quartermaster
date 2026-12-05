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
}
