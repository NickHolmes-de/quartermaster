using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class ClipFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly List<string> _events = [];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Make_MakesEveryClip_ThenKeepsThem()
    {
        var files = new ClipFiles(_folder);
        using var voice = Voice();

        Assert.Equal(ClipTable.All.Count, files.Stale().Count);
        Assert.Equal(ClipTable.All.Count, files.Make(voice));
        Assert.Empty(files.Stale());
        Assert.Equal(0, files.Make(voice));
        Assert.True(File.Exists(Path.Combine(_folder, "say_again.wav")));
    }

    [Fact]
    public void Begin_StoppedAfterOneClip_KeepsItAndLeavesTheRestStale()
    {
        var files = new ClipFiles(_folder);
        using var voice = Voice();
        files.Make(voice);
        var list = Path.Combine(_folder, ClipFiles.ListName);
        File.WriteAllLines(list, File.ReadAllLines(list).Where(l => !l.StartsWith("too_long\t", StringComparison.Ordinal) && !l.StartsWith("say_again\t", StringComparison.Ordinal)));
        var stale = files.Stale().Select(c => c.Name).ToList();

        var making = files.Begin();
        var made = making.MakeNext(voice);

        Assert.Equal(2, making.Count);
        Assert.Equal(1, making.Made);
        Assert.Equal(stale[0], made);
        Assert.Equal([stale[1]], files.Stale().Select(c => c.Name));
    }

    [Fact]
    public void Begin_NothingStale_MakesNoneAndKeepsTheList()
    {
        var files = new ClipFiles(_folder);
        using var voice = Voice();
        files.Make(voice);
        _events.Clear();

        var making = files.Begin();

        Assert.Equal(0, making.Count);
        Assert.Null(making.MakeNext(voice));
        Assert.Empty(_events);
        Assert.Empty(files.Stale());
    }

    [Fact]
    public void Make_SpeaksTheWordsWithFiguresAndSignsReady()
    {
        using var voice = Voice();

        new ClipFiles(_folder).Make(voice);

        Assert.Contains("say Say again.", _events);
        Assert.Contains("say Eject?", _events);
        Assert.Contains("say Say confirm.", _events);
    }

    [Fact]
    public void Stale_AClipWhoseLineDiffers_IsMadeAgain()
    {
        var files = new ClipFiles(_folder);
        using var voice = Voice();
        files.Make(voice);
        var list = Path.Combine(_folder, ClipFiles.ListName);
        File.WriteAllLines(list, File.ReadAllLines(list).Select(l => l.StartsWith("too_long\t", StringComparison.Ordinal) ? "too_long\tchanged\tvoice\tmodel" : l));

        Assert.Equal(["too_long"], files.Stale().Select(c => c.Name));
    }

    [Fact]
    public void Load_ReadsTheSamplesWritten_AndNullForAMissingClip()
    {
        Directory.CreateDirectory(_folder);
        ClipFiles.WriteWave(Path.Combine(_folder, "cancelled.wav"), [0f, 0.5f, -0.5f, 1f]);
        var files = new ClipFiles(_folder);

        var samples = files.Load("cancelled");

        Assert.NotNull(samples);
        Assert.Equal([0f, 0.5f, -0.5f, 1f], samples.Select(s => MathF.Round(s, 3)));
        Assert.Null(files.Load("say_again"));
    }

    [Fact]
    public void ReadWave_RefusesAnotherFormat()
    {
        var path = Path.Combine(_folder, "x.wav");
        Directory.CreateDirectory(_folder);
        ClipFiles.WriteWave(path, [0.1f]);
        var bytes = File.ReadAllBytes(path);
        bytes[24] = 0x44; // 44,100 Hz's low byte, so that the rate is not the clips'

        Assert.Null(ClipFiles.ReadWave(bytes));
        Assert.Null(ClipFiles.ReadWave("not a wave"u8));
    }

    private FakeSynthesis Voice() =>
        new(new Lexicon(ClipTable.All.SelectMany(c => c.Words.Split(' ', '.', '?', ',', '\'')).Where(w => w.Length > 0).Append("couldn't").Append("isn't").Append("can't")), _events);
}
