using Mags.Protocol;
using MagsUI.Report;

namespace Mags.Tests.MagsUI.Report;

public sealed class UnplacedPageModelTests
{
    private readonly UnplacedPageModel _page = new();
    private readonly List<UiMessage.SetLabel> _answered = [];

    public UnplacedPageModelTests() => _page.Answered += _answered.Add;

    private static AppMessage.UnplacedEntries List(int leftOut = 0, int listing = 5) => new(
        listing,
        [
            new UnplacedKind(0, Credit: false, "a debit, on foot\u0007", 2, [new UnplacedEntry(1, "12:01  -1,000 aUEC"), new UnplacedEntry(2, "12:02  -500 aUEC")]),
            new UnplacedKind(3, Credit: true, "a credit, on foot", 1, [new UnplacedEntry(4, "12:04  +40,000 aUEC")]),
        ],
        [new UnknownCharges("Lorville, 12:00, AEGS_Example", [new UnplacedEntry(6, "12:01  -600 aUEC")])],
        leftOut);

    [Fact]
    public void Show_OffersEachKindItsAnswers_CleansItsWords_AndHidesEachEntrysAnswers()
    {
        _page.Show(List());

        var debits = _page.Kinds[0];
        Assert.Equal("a debit, on foot?", debits.Words);
        Assert.Equal(LabelChoices.Debit.Count, debits.Choices.Count);
        Assert.Equal("What are they?", debits.Question);
        Assert.True(debits.Splits);
        Assert.All(debits.Entries, entry => Assert.False(entry.ShowsChoices));
        Assert.Equal("What is it?", _page.Kinds[1].Question);
        Assert.False(_page.Kinds[1].Splits);
        Assert.Equal(["Fuel", "Ammunition", "Repair"], _page.Stops[0].Charges[0].Choices.Select(choice => choice.Text));
        Assert.True(_page.Stops[0].Charges[0].ShowsChoices);
        Assert.True(_page.CanAnswer);
        Assert.Null(_page.Note);
    }

    [Fact]
    public void Choice_ForTheKind_SendsItsListingAndId_AndTurnsTheAnswersOffUntilTheNextList()
    {
        _page.Show(List());

        _page.Kinds[0].Choices[1].Command.Execute(null);
        _page.Kinds[1].Choices[0].Command.Execute(null);

        Assert.Equal([new UiMessage.SetLabel(5, 0, LabelChoices.Debit[1])], _answered);
        Assert.False(_page.CanAnswer);

        _page.Show(List());
        Assert.True(_page.CanAnswer);
    }

    [Fact]
    public void EachOnItsOwn_ShowsEachEntrysAnswers_HidesTheKinds_AndAnEntrysChoiceNamesTheEntry()
    {
        _page.Show(List());
        var debits = _page.Kinds[0];

        debits.EachOnItsOwn = true;
        debits.Entries[1].Choices[^1].Command.Execute(null);

        Assert.False(debits.AnsweredWhole);
        Assert.All(debits.Entries, entry => Assert.True(entry.ShowsChoices));
        Assert.Equal([new UiMessage.SetLabel(5, 2, LabelChoice.SpendingApart)], _answered);
    }

    [Fact]
    public void Show_AfterAnAnswer_SaysSo_AndKeepsAKindAnsweredEntryByEntry()
    {
        Assert.False(_page.Show(List()));
        _page.Kinds[0].EachOnItsOwn = true;
        _page.Kinds[0].Entries[0].Choices[0].Command.Execute(null);

        Assert.True(_page.Show(List(listing: 6)));

        Assert.True(_page.Kinds[0].EachOnItsOwn);
        Assert.All(_page.Kinds[0].Entries, entry => Assert.True(entry.ShowsChoices));
        Assert.False(_page.Kinds[1].EachOnItsOwn);
    }

    [Fact]
    public void Show_AKindCutToOneEntry_StillAsksAboutThemAll_AndSaysHowManyMore()
    {
        _page.Show(new AppMessage.UnplacedEntries(1, [new UnplacedKind(0, Credit: false, "a debit", 400, [new UnplacedEntry(1, "12:01  -1 aUEC")])], [], 399));

        var kind = Assert.Single(_page.Kinds);
        Assert.Equal("What are they?", kind.Question);
        Assert.True(kind.Splits);
        Assert.Equal("And 399 more of this kind, not shown.", kind.More);
    }

    [Fact]
    public void Show_NothingWaiting_SaysSo_AndEntriesLeftOut_SaysHowMany()
    {
        _page.Show(new AppMessage.UnplacedEntries(1, [], [], 0));
        Assert.Equal(UnplacedPageModel.NothingWaits, _page.Note);

        _page.Show(List(leftOut: 7));
        Assert.Equal(UnplacedPageModel.LeftOut(7), _page.Note);
        Assert.Contains("7 entries", UnplacedPageModel.LeftOut(7), StringComparison.Ordinal);
    }

    [Fact]
    public void Wait_ClearsTheList_AndTurnsTheAnswersOff()
    {
        _page.Show(List());

        _page.Wait(ReportModel.NotConnected);

        Assert.Empty(_page.Kinds);
        Assert.Empty(_page.Stops);
        Assert.False(_page.CanAnswer);
        Assert.Equal(ReportModel.NotConnected, _page.Note);
    }
}
