using Mags.Protocol;
using MagsUI.Overlay;

namespace Mags.Tests.MagsUI.Overlay;

public sealed class ConversationPanelModelTests
{
    private readonly ConversationPanelModel _model = new();
    private readonly List<string> _asked = [];

    public ConversationPanelModelTests() => _model.AskRequested += _asked.Add;

    private static AppMessage.ConversationLine Line(int id, ConversationKind kind, string text) =>
        new(id, kind, new TimeOnly(20, 5, 30), text);

    [Fact]
    public void Shown_EachKind_IsCleanedWithItsMarkAndTheTimeOfDay()
    {
        var heard = ConversationPanelModel.Shown(Line(1, ConversationKind.Heard, "what's my balance"));
        var typed = ConversationPanelModel.Shown(Line(2, ConversationKind.Typed, "fuel to Hurston"));
        var sent = ConversationPanelModel.Shown(Line(3, ConversationKind.Sent, "Deploy landing gear"));
        var answer = ConversationPanelModel.Shown(Line(4, ConversationKind.Answer, "Twelve‮ thousand."));

        Assert.Equal(new ConversationPanelLine(1, "20:05", "“what's my balance”", true), heard);
        Assert.Equal(new ConversationPanelLine(2, "20:05", "“fuel to Hurston”", true), typed);
        Assert.Equal(new ConversationPanelLine(3, "20:05", "✓ Deploy landing gear", false), sent);
        Assert.DoesNotContain('‮', answer.Text);
        Assert.False(answer.Player);
    }

    [Fact]
    public void Show_TheHistory_TakesThePlaceOfWhatThePanelHeld()
    {
        _model.Add(Line(1, ConversationKind.Answer, "Old."));

        _model.Show(new AppMessage.Conversation([Line(5, ConversationKind.Heard, "hi"), Line(6, ConversationKind.Answer, "Hello.")]));

        Assert.Equal([5, 6], _model.Lines.Select(line => line.Id));
    }

    [Fact]
    public void Add_ALineTheHistoryAlreadyHolds_IsSkipped()
    {
        _model.Show(new AppMessage.Conversation([Line(5, ConversationKind.Answer, "Hello.")]));

        _model.Add(Line(5, ConversationKind.Answer, "Hello."));
        _model.Add(Line(6, ConversationKind.Answer, "Again."));

        Assert.Equal([5, 6], _model.Lines.Select(line => line.Id));
    }

    [Fact]
    public void Add_PastTheMostLines_DropsTheOldest()
    {
        for (var id = 1; id <= ConversationPanelModel.MostLines + 3; id++)
        {
            _model.Add(Line(id, ConversationKind.Answer, "Line."));
        }

        Assert.Equal(ConversationPanelModel.MostLines, _model.Lines.Count);
        Assert.Equal(4, _model.Lines[0].Id);
    }

    [Fact]
    public void Send_AQuestion_AsksItTrimmedAndClearsTheField()
    {
        _model.Field = "  how much did I make today?  ";

        Assert.True(_model.Send());

        Assert.Equal(["how much did I make today?"], _asked);
        Assert.Equal("", _model.Field);
    }

    [Fact]
    public void Send_AnEmptyField_AsksNothing()
    {
        _model.Field = "   ";

        Assert.False(_model.Send());

        Assert.Empty(_asked);
        Assert.Equal("   ", _model.Field);
    }

    [Fact]
    public void Field_PastTheLongestQuestion_IsCut()
    {
        _model.Field = new string('a', UiMessage.LongestTypedQuestion + 20);

        Assert.Equal(UiMessage.LongestTypedQuestion, _model.Field.Length);
    }

    [Fact]
    public void Cut_ASurrogatePairAtTheBound_IsLeftOutWhole()
    {
        var text = new string('a', UiMessage.LongestTypedQuestion - 1) + "😀";

        var cut = ConversationPanelModel.Cut(text);

        Assert.Equal(new string('a', UiMessage.LongestTypedQuestion - 1), cut);
    }

    [Fact]
    public void GiveBack_AnEmptyField_PutsTheQuestionBack()
    {
        _model.GiveBack("fuel to Hurston");

        Assert.Equal("fuel to Hurston", _model.Field);
    }

    [Fact]
    public void GiveBack_AFieldTypedInSince_KeepsWhatWasTyped()
    {
        _model.Field = "another";

        _model.GiveBack("fuel to Hurston");

        Assert.Equal("another", _model.Field);
    }

    [Fact]
    public void Clear_EmptiesTheHistory()
    {
        _model.Add(Line(1, ConversationKind.Answer, "Hello."));

        _model.Clear();

        Assert.Empty(_model.Lines);
    }
}
