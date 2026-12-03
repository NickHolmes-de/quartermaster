using Quartermaster.Logging;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

public sealed class SpelledWordsTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static readonly Lexicon Words = new(["mining", "made", "at", "z", "q", "x"]);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;

    public SpelledWordsTests()
    {
        Directory.CreateDirectory(_folder);
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
    }

    private string ListPath => Path.Combine(_folder, SpelledWords.FileName);

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void ATextWithTwoUnknownWords_AddsBothAtOne_AndTheSameTextAgainRaisesBothToTwo()
    {
        Speak(ListPath, "Mining made Zorblax at Quimbly.");
        Assert.Equal(["quimbly\t1", "zorblax\t1"], Lines());

        Speak(ListPath, "Mining made Zorblax at Quimbly.");
        Assert.Equal(["quimbly\t2", "zorblax\t2"], Lines());
    }

    [Fact]
    public void AKnownWord_IsNeverAdded()
    {
        var list = new SpelledWords(ListPath, _log);
        list.Load(Words);

        list.Add(Words.Unknown("Mining made Zorblax."));

        Assert.Equal(["zorblax"], list.Counts.Keys);
        Assert.Equal(["zorblax\t1"], File.ReadAllLines(ListPath));
    }

    [Fact]
    public void ATextWithNoWordSpelled_WritesNoList()
    {
        Speak(ListPath, "Mining made.");

        Assert.False(File.Exists(ListPath));
    }

    [Fact]
    public void TheCounts_SurviveANewLoad()
    {
        var first = new SpelledWords(ListPath, _log);
        first.Load(Words);
        first.Add(["zorblax", "zorblax", "quimbly"]);

        var second = new SpelledWords(ListPath, _log);
        second.Load(Words);

        Assert.Equal(2, second.Counts["zorblax"]);
        Assert.Equal(1, second.Counts["quimbly"]);
    }

    [Fact]
    public void AWordGivenAnEntry_LeavesTheListAtTheNextLoad()
    {
        File.WriteAllLines(ListPath, ["zorblax\t3", "quimbly\t1"]);

        var list = new SpelledWords(ListPath, _log);
        list.Load(new Lexicon(["zorblax"]));

        Assert.Equal(["quimbly"], list.Counts.Keys);
        Assert.Equal(["quimbly\t1"], File.ReadAllLines(ListPath));
    }

    [Fact]
    public void ALineThatCantBeRead_IsDropped()
    {
        File.WriteAllLines(ListPath, ["zorblax\t3", "no count", "quimbly\tmany", "\t2", "vexil\t-1", "", "Brask\t2"]);

        var list = new SpelledWords(ListPath, _log);
        list.Load(Words);

        Assert.Equal(["brask", "zorblax"], list.Counts.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["zorblax\t3", "brask\t2"], File.ReadAllLines(ListPath));
    }

    [Fact]
    public void AListThatCantBeWritten_LeavesSpeakingUnharmed_AndLogsNoWord()
    {
        // A folder where the file should be makes every write fail.
        var blocked = Path.Combine(_folder, "blocked");
        Directory.CreateDirectory(blocked);

        var events = Speak(blocked, "Mining made Zorblax.");

        Assert.Single(events);
        Assert.Contains("The list of words spelled out can't be written", Log(), StringComparison.Ordinal);
        Assert.Contains("Spoke 1 sentences", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("zorblax", Log(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void AListThatCantBeRead_IsLeftAsItIs()
    {
        File.WriteAllLines(ListPath, ["zorblax\t3"]);
        var list = new SpelledWords(ListPath, _log);
        using (new FileStream(ListPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            list.Load(Words);
        }

        list.Add(["quimbly"]);

        Assert.Equal(["zorblax\t3"], File.ReadAllLines(ListPath));
        Assert.Contains("The list of words spelled out can't be read", Log(), StringComparison.Ordinal);
    }

    [Fact]
    public void ACountAtTheLargest_StaysThere()
    {
        File.WriteAllLines(ListPath, ["zorblax\t2147483647", "zorblax\t2147483647"]);
        var list = new SpelledWords(ListPath, _log);
        list.Load(Words);

        list.Add(["zorblax"]);

        Assert.Equal(["zorblax\t2147483647"], File.ReadAllLines(ListPath));
    }

    [Fact]
    public void MarkerWordsThroughTheSpeaker_AreInTheList_AndNoneInTheLog()
    {
        Speak(ListPath, "Mining made MARKERALPHA at MARKERBRAVO. MARKERALPHA!");

        Assert.Equal(["markeralpha\t2", "markerbravo\t1"], File.ReadAllLines(ListPath));
        Assert.Contains("3 words spelled out", Log(), StringComparison.Ordinal);
        Assert.DoesNotContain("MARKER", Log(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Speaks the text through a speaker of its own with the list at the path, and gives what the voice was handed.</summary>
    private List<string> Speak(string path, string text)
    {
        var events = new List<string>();
        using var speaker = new Speaker(new FakeAudioOutput(), new FakeSynthesisLoader(Words, events), new ClipFiles(_folder), _ => { }, TimeProvider.System, _log, new SpelledWords(path, _log));
        speaker.Start();
        speaker.Say(new TextSaying(text));
        Assert.True(speaker.WaitUntilQuiet(Wait));
        return events;
    }

    private string[] Lines() => File.ReadAllLines(ListPath);

    private string Log() => _logText.ToString();
}
