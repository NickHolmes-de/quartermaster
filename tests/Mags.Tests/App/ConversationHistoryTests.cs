using Mags.App;
using Mags.Protocol;

namespace Mags.Tests.App;

/// <summary>The history's bounds (DATA-28): its lines, its size as the message that sends it, and a line's length.</summary>
public sealed class ConversationHistoryTests
{
    private static AppMessage.ConversationLine Line(int id, string text) =>
        new(id, ConversationKind.Answer, new TimeOnly(12, 0, 0), ConversationHistory.Cut(text));

    [Fact]
    public void Add_PastTheMostLines_DropsTheOldest()
    {
        var history = new ConversationHistory();

        for (var id = 1; id <= ConversationHistory.MostLines + 5; id++)
        {
            history.Add(Line(id, "Mining made 41,000 aUEC."));
        }

        Assert.Equal(ConversationHistory.MostLines, history.Lines.Count);
        Assert.Equal(6, history.Lines[0].Id);
    }

    [Fact]
    public void Add_LongLinesOfEscapedText_KeepTheMessageWithinItsBound()
    {
        // Each apostrophe and each character outside ASCII is written as a six-byte escape, so that 2,000 of them take
        // 12,000 bytes: the bound is on the JSON as written, not on the text.
        var history = new ConversationHistory();
        var escaped = string.Concat(Enumerable.Repeat("é'", ConversationHistory.LongestLine / 2));

        for (var id = 1; id <= 20; id++)
        {
            history.Add(Line(id, escaped));
        }

        Assert.InRange(MessageLength.Of(history.Message), 1, ConversationHistory.MostBytes);
        Assert.True(history.Lines.Count < 20);
        Assert.Equal(20, history.Lines[^1].Id);
    }

    [Fact]
    public void Add_TheMostLinesOfTheLongestEscapedText_FitsOnePipeMessage()
    {
        var history = new ConversationHistory();
        var escaped = new string('\'', ConversationHistory.LongestLine);

        for (var id = 1; id <= ConversationHistory.MostLines; id++)
        {
            history.Add(Line(id, escaped));
        }

        Assert.InRange(MessageLength.Of(history.Message), 1, MessageLength.Max);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void Bytes_IsTheMessagesLengthAsWritten(int lines)
    {
        var history = new ConversationHistory();
        for (var id = 1; id <= lines; id++)
        {
            history.Add(Line(id, $"Line {id}: it's é and \"quoted\"."));
        }

        Assert.Equal(MessageLength.Of(history.Message), history.Bytes);
    }

    [Fact]
    public void Cut_ALineLongerThanTheMost_IsCutThere()
    {
        Assert.Equal(ConversationHistory.LongestLine, ConversationHistory.Cut(new string('a', 5000)).Length);
        Assert.Equal("short", ConversationHistory.Cut("short"));
    }

    [Fact]
    public void Cut_ASurrogatePairAtTheCut_IsNotSplit()
    {
        var text = new string('a', ConversationHistory.LongestLine - 1) + "😀" + "tail";

        var cut = ConversationHistory.Cut(text);

        Assert.Equal(ConversationHistory.LongestLine - 1, cut.Length);
        Assert.False(char.IsHighSurrogate(cut[^1]));
    }

    [Fact]
    public void Message_HoldsTheLinesOldestFirst_AndNamesNoTextWhenPrinted()
    {
        var history = new ConversationHistory();
        history.Add(Line(1, "MARKERFIRST"));
        history.Add(Line(2, "MARKERSECOND"));

        var message = history.Message;

        Assert.Equal([1, 2], message.Lines.Select(line => line.Id));
        Assert.DoesNotContain("MARKER", message.ToString(), StringComparison.Ordinal);
    }
}
