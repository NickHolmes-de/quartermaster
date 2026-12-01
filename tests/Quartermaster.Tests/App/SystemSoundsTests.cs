using Quartermaster.App;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

public sealed class SystemSoundsTests
{
    [Theory]
    [InlineData("confirm_eject", true)]
    [InlineData("say_again", false)]
    [InlineData("callouts_muted", false)]
    public void StandIn_AQuestionsClip_HasTheQuestionsSound_TheRestTheWarnings(string clip, bool question)
    {
        Assert.Equal(question, ClipTable.IsQuestion(clip));
        Assert.Equal(question ? SystemSound.Question : SystemSound.Warning, SystemSounds.StandIn(clip));
    }

    [Fact]
    public void IsQuestion_HoldsForEveryDestructiveCommandsClip() =>
        Assert.All(ClipTable.All.Where(c => c.Words.EndsWith("Say confirm.", StringComparison.Ordinal)), c => Assert.True(ClipTable.IsQuestion(c.Name)));
}
