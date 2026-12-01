using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

public sealed class OwnPhrasesTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly Callouts _callouts = new();
    /// <summary>What was said, by its case of <see cref="Saying"/>.</summary>
    private readonly List<object> _said = [];
    private readonly List<bool> _requested = [];
    private readonly OwnPhrases _phrases;

    public OwnPhrasesTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _phrases = new OwnPhrases(_callouts, s => _said.Add(s.Value!), _requested.Add, _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void MuteCallouts_ThenCalloutsOn_MuteAndUnmuteWithTheirClipsAndLogLines()
    {
        _phrases.Said(WholePhraseKind.MuteCallouts);
        Assert.True(_callouts.Muted);

        _phrases.Said(WholePhraseKind.CalloutsOn);
        Assert.False(_callouts.Muted);

        Assert.Equal(["callouts_muted", "callouts_on"], _said.Select(s => Assert.IsType<ClipSaying>(s).Clip));
        var log = _logText.ToString();
        Assert.Contains("The callouts were muted", log, StringComparison.Ordinal);
        Assert.Contains("The callouts' mute ended", log, StringComparison.Ordinal);
        Assert.Empty(_requested);
    }

    [Fact]
    public void Debrief_AndDebriefSession_AskForTheirDebrief()
    {
        _phrases.Said(WholePhraseKind.Debrief);
        _phrases.Said(WholePhraseKind.DebriefSession);

        Assert.Equal([false, true], _requested);
        Assert.Empty(_said);
    }
}
