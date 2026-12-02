using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

/// <summary>The bands of a status field against made-up thresholds, and the table's fields not yet set (#356).</summary>
public sealed class StatusBandsTests
{
    private static readonly FieldBands Temperature = new(LowWord: "cold", LowBelow: 35, HighWord: "hot", HighAbove: 38.5);

    [Theory]
    [InlineData(34.9, "cold")]
    [InlineData(35, "normal")]
    [InlineData(38.5, "normal")]
    [InlineData(38.6, "hot")]
    public void Of_BothThresholdsSet_GivesEachBand(double value, string band) =>
        Assert.Equal(band, Temperature.Of(value));

    [Theory]
    [InlineData(0.19, "low")]
    [InlineData(0.2, "normal")]
    public void Of_ALowBand_GivesLowBelowItsThreshold(double value, string band) =>
        Assert.Equal(band, new FieldBands(LowWord: "low", LowBelow: 0.2).Of(value));

    [Theory]
    [InlineData(113, "normal")]
    [InlineData(114, "high")]
    public void HeartRate_IsHighAbove113(double value, string band) =>
        Assert.Equal(band, StatusBands.HeartRate.Of(value));

    [Fact]
    public void Of_AThresholdNotYetSet_GivesNoBand()
    {
        Assert.Null(new FieldBands(LowWord: "cold", LowBelow: 35, HighWord: "hot", HighAbove: null).Of(40));
        Assert.All(
            [StatusBands.Health, StatusBands.Oxygen, StatusBands.Food, StatusBands.Drink, StatusBands.BodyTemperature],
            bands => Assert.Null(bands.Of(0)));
    }

    [Fact]
    public void Field_NoValue_IsUnknownWithNoFigure_AndAValueWithNoBandHasItsFigure()
    {
        Assert.Equal(new StatusField(null, "unknown"), StatusField.Of(null, Figures.Share, StatusBands.Health));
        Assert.Equal(new StatusField("21%", null), StatusField.Of(0.214, Figures.Share, StatusBands.Health));
        Assert.Equal(new StatusField(null, "unknown"), StatusField.State(null));
    }
}
