using Quartermaster.Reports;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Text;

public sealed class DecimalsTests
{
    [Theory]
    [InlineData(0.35, 1, "0.4")]
    [InlineData(1.15, 1, "1.2")]
    [InlineData(1.45, 1, "1.5")]
    [InlineData(-1.45, 1, "-1.5")]
    [InlineData(-0.04, 1, "0.0")]
    [InlineData(12.5, 0, "13")]
    [InlineData(-0.4, 0, "0")]
    [InlineData(2, 2, "2.00")]
    public void Fixed_RoundsTheDecimalItReadsAsHalfAwayFromZero(double value, int places, string written) =>
        Assert.Equal(written, Decimals.Fixed(value, places));

    /// <summary>A run of exactly 21 minutes is 0.4 hours in the report and the voice alike (#250).</summary>
    [Theory]
    [InlineData(0.35, "0.4")]
    [InlineData(1.15, "1.2")]
    [InlineData(1.45, "1.5")]
    public void Hours_AreTheSameInTheReportAndTheVoice(double hours, string written)
    {
        Assert.Equal(written, Figures.Hours(hours));
        Assert.Equal(written + " h", ReportWriter.Hours(hours));
    }
}
