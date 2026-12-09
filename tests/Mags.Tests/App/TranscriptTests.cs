using Mags.App;
using Mags.Logging;

namespace Mags.Tests.App;

public sealed class TranscriptTests
{
    [Fact]
    public void For_ABuildWithoutTheTranscript_GivesNothing_AndItsVersionDoesNotNameIt()
    {
        using var text = new StringWriter();
        var log = new AppLog(text, TimeProvider.System, profile: null);

        Assert.False(Transcript.Written);
        Assert.Null(Transcript.For(log));
        Assert.DoesNotContain("transcript", BuildVersion.Informational, StringComparison.Ordinal);
    }
}
