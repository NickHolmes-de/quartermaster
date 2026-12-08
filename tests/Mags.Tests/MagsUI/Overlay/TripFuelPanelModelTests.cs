using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class TripFuelPanelModelTests
{
    [Fact]
    public void Line_EnoughFuel_GivesTheSharesAndNoWarning()
    {
        var line = TripFuelPanelModel.Line(new TripFuelKind(FuelName.Hydrogen, 3, 0.18, 0.41, 0.26, 0.33, TripVerdict.Enough));

        Assert.Equal(new TripFuelLine("Trip hydrogen: usually 18 % of the tank, 41 % left after (most 26 %, 33 % left)", null), line);
    }

    [Fact]
    public void Line_Tight_WarnsTight()
    {
        var line = TripFuelPanelModel.Line(new TripFuelKind(FuelName.Quantum, 3, 0.3, 0.1, 0.45, -0.05, TripVerdict.Tight));

        Assert.Equal(new TripFuelLine("Trip quantum fuel: usually 30 % of the tank, 10 % left after (most 45 %, runs dry)", "Tight"), line);
    }

    [Fact]
    public void Line_NotEnough_WarnsNotEnoughAndSaysItRunsDry()
    {
        var line = TripFuelPanelModel.Line(new TripFuelKind(FuelName.Hydrogen, 5, 0.5, -0.1, 0.6, -0.2, TripVerdict.NotEnough));

        Assert.Equal(new TripFuelLine("Trip hydrogen: usually 50 % of the tank, runs dry (most 60 %, runs dry)", "Not enough"), line);
    }

    [Fact]
    public void Show_AReadingThenNone_ShowsAndHidesRaisingEachChange()
    {
        var model = new TripFuelPanelModel();
        var raised = 0;
        model.ShowingChanged += () => raised++;
        var reading = new AppMessage.TripFuelReading([new TripFuelKind(FuelName.Hydrogen, 3, 0.18, 0.41, 0.26, 0.33, TripVerdict.Enough)]);

        model.Show(reading);
        Assert.True(model.Showing);
        Assert.Single(model.Lines);

        model.Show(new AppMessage.TripFuelReading(null));

        Assert.False(model.Showing);
        Assert.True(model.Empty);
        Assert.Equal(2, raised);
    }
}
