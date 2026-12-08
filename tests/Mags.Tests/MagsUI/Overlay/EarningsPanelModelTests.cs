using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class EarningsPanelModelTests
{
    [Fact]
    public void LinesOf_EveryFigure_GivesALineEachInOrder()
    {
        var lines = EarningsPanelModel.LinesOf(new AppMessage.EarningsReading(
            61_300,
            new OpenRunReading(ActivityName.Trade, 12_400, 25),
            new LastRunReading(ActivityName.Mining, 48_200)));

        Assert.Equal(
            ["This session: 61,300 aUEC an hour", "Trading: 12,400 aUEC spent, 25 min", "Last run, mining: 48,200 aUEC profit"],
            lines);
    }

    [Fact]
    public void LinesOf_FiguresBelowZero_ArePositiveWithTheirWord()
    {
        var lines = EarningsPanelModel.LinesOf(new AppMessage.EarningsReading(-3_400, null, new LastRunReading(ActivityName.Contract, -1_500)));

        Assert.Equal(["This session: 3,400 aUEC an hour down", "Last run, contract: 1,500 aUEC loss"], lines);
    }

    [Fact]
    public void LinesOf_AnOpenRunPastAnHour_GivesItsHoursAndMinutes()
    {
        var lines = EarningsPanelModel.LinesOf(new AppMessage.EarningsReading(null, new OpenRunReading(ActivityName.Mining, 0, 135), null));

        Assert.Equal(["Mining: 0 aUEC spent, 2 h 15 min"], lines);
    }

    [Fact]
    public void Show_AFigureThenNone_ShowsAndHidesRaisingEachChange()
    {
        var model = new EarningsPanelModel();
        var raised = 0;
        model.ShowingChanged += () => raised++;

        model.Show(new AppMessage.EarningsReading(10_000, null, null));
        model.Show(new AppMessage.EarningsReading(10_100, null, null));
        Assert.True(model.Showing);

        model.Show(AppMessage.EarningsReading.None);

        Assert.False(model.Showing);
        Assert.True(model.Empty);
        Assert.Equal(2, raised);
    }
}
