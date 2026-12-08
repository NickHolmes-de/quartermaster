using Mags.Protocol;
using MagsUI.Report;

namespace Mags.Tests.MagsUI.Report;

public sealed class ReportModelTests
{
    private readonly ReportModel _model = new();
    private readonly List<string> _asked = [];

    public ReportModelTests() => _model.PeriodAsked += _asked.Add;

    private static AppMessage.ReportPage Page(string period, ReportPageName name, params ReportTable[] tables) =>
        new(period, name, [], tables, 0);

    [Fact]
    public void New_EachPageSaysItIsNotConnected() =>
        Assert.All(_model.ReportPages, page => Assert.Equal([ReportModel.NotConnected], page.Notes));

    [Fact]
    public void Opened_AsksForAllTime_AndTheUnplacedEntries_AndEachPageWaits()
    {
        var unplaced = 0;
        _model.UnplacedAsked += () => unplaced++;

        _model.Opened();

        Assert.Equal(1, unplaced);
        Assert.Equal(ReportModel.Waiting, _model.Unplaced.Note);
        Assert.Equal([ReportPeriod.AllTime], _asked);
        Assert.All(_model.ReportPages, page => Assert.Equal([ReportModel.Waiting], page.Notes));
    }

    [Fact]
    public void Show_TheMonths_OffersThemAfterAllTime_AsTheirNames()
    {
        _model.Show(new AppMessage.ReportPeriods(["2026-12", "2026-11", "not a month"]));

        Assert.Equal(["All time", "December 2026", "November 2026"], _model.Periods.Select(choice => choice.Text));
        Assert.Equal(ReportPeriod.AllTime, _model.Selected?.Period);
    }

    [Fact]
    public void Selected_AMonth_AsksForIt_AndAPageOfAnotherPeriodIsDropped()
    {
        _model.Opened();
        _model.Show(new AppMessage.ReportPeriods(["2026-11"]));

        _model.Selected = _model.Periods[1];
        _model.Show(Page(ReportPeriod.AllTime, ReportPageName.Earnings, new ReportTable("Late", [["x"]])));

        Assert.Equal([ReportPeriod.AllTime, "2026-11"], _asked);
        Assert.Equal([ReportModel.Waiting], _model.ReportPages[0].Notes);
        Assert.Empty(_model.ReportPages[0].Tables);
    }

    [Fact]
    public void Show_TheMonthsWithoutTheMonthPicked_AsksForAllTime()
    {
        _model.Opened();
        _model.Show(new AppMessage.ReportPeriods(["2026-11"]));
        _model.Selected = _model.Periods[1];

        _model.Show(new AppMessage.ReportPeriods(["2026-12"]));

        Assert.Equal([ReportPeriod.AllTime, "2026-11", ReportPeriod.AllTime], _asked);
        Assert.Equal(ReportPeriod.AllTime, _model.Selected?.Period);
    }

    [Fact]
    public void Selected_WhileNotConnected_AsksNothing_AndOpenedAsksForIt()
    {
        _model.Opened();
        _model.Show(new AppMessage.ReportPeriods(["2026-11"]));
        _model.Forget();

        _model.Selected = _model.Periods[1];

        Assert.Equal([ReportPeriod.AllTime], _asked);
        Assert.All(_model.ReportPages, page => Assert.Equal([ReportModel.NotConnected], page.Notes));

        _model.Opened();

        Assert.Equal([ReportPeriod.AllTime, "2026-11"], _asked);
        Assert.All(_model.ReportPages, page => Assert.Equal([ReportModel.Waiting], page.Notes));
    }

    [Fact]
    public void Show_APage_CleansEveryCell_AndLeavesOutAColumnEmptyInEveryRow()
    {
        _model.Opened();

        _model.Show(Page(ReportPeriod.AllTime, ReportPageName.Losses, new ReportTable("By ship\u202E", [["AEGS\u0007Gladius", "", "1 loss"], ["DRAK_Cutter", "", "2 losses"]])));

        var table = Assert.Single(_model.ReportPages[2].Tables);
        Assert.Equal("By ship?", table.Title);
        Assert.Equal(2, table.Columns);
        Assert.Equal<IReadOnlyList<string>>([["AEGS?Gladius", "1 loss"], ["DRAK_Cutter", "2 losses"]], table.Rows);
        Assert.Empty(_model.ReportPages[2].Notes);
    }

    [Fact]
    public void Show_APageWithRowsLeftOut_SaysHowMany()
    {
        _model.Opened();

        _model.Show(new AppMessage.ReportPage(ReportPeriod.AllTime, ReportPageName.Earnings, ["A note."], [], 12));

        Assert.Equal(["A note.", ReportPageModel.LeftOut(12)], _model.ReportPages[0].Notes);
        Assert.Contains("12 rows", ReportPageModel.LeftOut(12), StringComparison.Ordinal);
    }

    [Fact]
    public void ShowUnplaced_ShowsTheUnplacedEntriesPage_LastInTheList()
    {
        _model.ShowUnplaced(again: false);

        Assert.Same(_model.Unplaced, _model.Current);
        Assert.Same(_model.Unplaced, _model.Pages[^1]);
    }

    [Fact]
    public void Show_TheUnplacedEntriesAfterAnAnswer_AsksForThePeriodAgain()
    {
        _model.Opened();
        _model.Show(new AppMessage.UnplacedEntries(1, [new UnplacedKind(0, Credit: true, "a credit", 1, [new UnplacedEntry(1, "x")])], [], 0));
        _model.Unplaced.Kinds[0].Choices[0].Command.Execute(null);

        _model.Show(new AppMessage.UnplacedEntries(2, [], [], 0));

        Assert.Equal([ReportPeriod.AllTime, ReportPeriod.AllTime], _asked);
    }

    [Fact]
    public void ShowUnplaced_Again_AsksForTheListAgain_OnlyWhileConnected()
    {
        var unplaced = 0;
        _model.UnplacedAsked += () => unplaced++;

        _model.ShowUnplaced(again: true);
        Assert.Equal(0, unplaced);

        _model.Opened();
        _model.ShowUnplaced(again: true);
        Assert.Equal(2, unplaced);
        Assert.Equal(ReportModel.Waiting, _model.Unplaced.Note);
    }

    [Fact]
    public void Show_TheUnplacedEntries_GoToTheirPage()
    {
        _model.Opened();

        _model.Show(new AppMessage.UnplacedEntries(1, [], [], 0));

        Assert.Equal(UnplacedPageModel.NothingWaits, _model.Unplaced.Note);
    }

    [Fact]
    public void Forget_EachPageSaysItIsNotConnected()
    {
        _model.Opened();
        _model.Show(Page(ReportPeriod.AllTime, ReportPageName.Fuel, new ReportTable("Routes", [["a"]])));

        _model.Forget();

        Assert.Empty(_model.ReportPages[3].Tables);
        Assert.Equal([ReportModel.NotConnected], _model.ReportPages[3].Notes);
    }
}
