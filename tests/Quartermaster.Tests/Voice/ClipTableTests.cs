using Quartermaster.Voice.Commands;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

public sealed class ClipTableTests
{
    [Fact]
    public void EachClip_HasAUniqueName_AndNoDigit()
    {
        Assert.Equal(ClipTable.All.Count, ClipTable.All.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ClipTable.All, clip => Assert.DoesNotContain(clip.Words, char.IsDigit));
    }

    [Fact]
    public void EachReply_PlaysAClipOfTheTable_OrTheTone()
    {
        Reply[] plain = [new Sent(), new SayAgain(), new NoFocus(), new NotBound(), new GameRefused(), new NoGame(), new OnlyFirstThree(), new Cancelled()];
        var replies = plain.Concat(PhraseTable.Commands.Where(c => c.Destructive).Select(c => (Reply)new Question(c)));

        Assert.All(replies, reply => Assert.True(reply.Clip == ClipTable.ToneName || ClipTable.Find(reply.Clip) is not null, reply.Clip));
    }

    [Fact]
    public void TheQuestions_AskForTheConfirmation()
    {
        Assert.Equal("Eject? Say confirm.", ClipTable.Find("confirm_eject")?.Words);
        Assert.Equal("Self destruct? Say confirm.", ClipTable.Find("confirm_self_destruct")?.Words);
    }

    [Fact]
    public void Question_IsADestructiveCommandsClip_AndOnlyItIsAQuestion()
    {
        var eject = PhraseTable.Commands.First(p => p.Destructive);

        Assert.NotNull(ClipTable.Find(ClipTable.Question(eject)));
        Assert.True(ClipTable.IsQuestion(ClipTable.Question(eject)));
        Assert.False(ClipTable.IsQuestion(ClipTable.SayAgain));
    }

    /// <summary>
    /// No clip's name is a string literal outside the table, so that a renamed clip is a compile error and not a
    /// system sound with a log line (#226).
    /// </summary>
    [Fact]
    public void ClipNames_AreLiteralsOnlyInTheTable()
    {
        var names = ClipTable.All.Select(c => c.Name).Append(ClipTable.ToneName).ToList();
        var found = RepoFiles.SourceFiles()
            .Where(path => Path.GetFileName(path) != "ClipTable.cs")
            .SelectMany(path => names.Where(name => File.ReadAllText(path).Contains($"\"{name}\"", StringComparison.Ordinal)).Select(name => $"{Path.GetFileName(path)}: {name}"))
            .ToList();

        // CommandRunner logs a command Windows or the game refused as "refused": a word of the log, not a clip. The pipe
        // names its message that closes a connection "refused": a word of the protocol, not a clip.
        Assert.Equal(["CommandRunner.cs: refused", "PipeMessage.cs: refused"], found.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Tone_IsShortAndQuietAtItsEnds()
    {
        var tone = Tone.Samples(ClipFiles.SampleRate);

        Assert.Equal(2880, tone.Length);
        Assert.Equal(0, tone[0], 3);
        Assert.Equal(0, tone[^1], 3);
        Assert.All(tone, s => Assert.InRange(s, -0.25f, 0.25f));
    }
}
