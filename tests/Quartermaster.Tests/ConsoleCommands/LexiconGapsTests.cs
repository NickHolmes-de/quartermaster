using Quartermaster.ConsoleCommands;
using Quartermaster.Ledger;
using Quartermaster.Places;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class LexiconGapsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);

    private static readonly Lexicon Words = new(["made", "up", "port", "cutlass", "black"]);

    private static readonly PlaceStore Store = new(PlaceStore.CurrentFormat, "LIVE", "made-up", "0.0", "0", T0,
    [
        new("StarMapObject.A", "Made-Up Port", PlaceKind.Station, null, true, null, [], []),
        new("StarMapObject.B", "Zyx Port", PlaceKind.Station, null, true, null, [], []),
        new("StarMapObject.C", "ZYX Station", PlaceKind.Station, null, true, null, [], []),
    ]);

    private static readonly LedgerRecord[] Records =
    [
        new() { Kind = LedgerKinds.Balance, Time = T0, Value = 1, At = new LedgerContext { Ship = "DRAK_Cutlass_Black" } },
        new() { Kind = LedgerKinds.Balance, Time = T0, Value = 2, At = new LedgerContext { Ship = "AEGS_Gladius", Contract = new LedgerContractRef { Issuer = "Qwex Security" } } },
        new() { Kind = LedgerKinds.Contract, Time = T0, Title = "Made-up", Issuer = "Qwex Security" },
    ];

    [Fact]
    public void Count_SplitsEachName_AndCountsDistinctWordsBySource()
    {
        var sources = LexiconGaps.Count(Words, [Store], Records);

        Assert.Equal(["places", "ships", "factions", "the app's own text"], sources.Select(s => s.Name));
        Assert.Equal(3, sources[0].Names);
        Assert.Equal(["station", "zyx"], sources[0].Words);
        Assert.Equal(2, sources[1].Names);
        Assert.Equal(["gladius"], sources[1].Words);
        Assert.Equal(1, sources[2].Names);
        Assert.Equal(["qwex", "security"], sources[2].Words);
        Assert.NotEmpty(sources[3].Words);
    }

    [Fact]
    public void Count_FindsNoGapInTheAppsOwnText_WhenTheLexiconHoldsItsWords()
    {
        var words = LexiconGaps.OwnText().SelectMany(t => new Lexicon([]).Unknown(SpokenText.ForVoice(t))).ToList();

        var sources = LexiconGaps.Count(new Lexicon(words), [], []);

        Assert.All(sources, s => Assert.Empty(s.Words));
        Assert.Contains("thirtieth", words);
        Assert.Contains("december", words);
        Assert.Contains("salvage", words);
    }

    [Fact]
    public void Write_PrintsTheCounts_AndTheWordsOnlyWithList()
    {
        var sources = LexiconGaps.Count(Words, [Store], Records);
        using var counts = new StringWriter();
        using var list = new StringWriter();

        LexiconGaps.Write(sources, list: false, counts);
        LexiconGaps.Write(sources, list: true, list);

        Assert.Contains("  places: 2, of 3 names", counts.ToString(), StringComparison.Ordinal);
        Assert.Contains("  factions: 2, of 1 names", counts.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("zyx", counts.ToString(), StringComparison.Ordinal);
        Assert.Contains($"places:{Environment.NewLine}station{Environment.NewLine}zyx{Environment.NewLine}", list.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_RefusesWithoutKokorosLexicon()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using var output = new StringWriter();

            var exit = await LexiconGaps.RunAsync(folder, AppContext.BaseDirectory, list: false, output, CancellationToken.None);

            Assert.Equal(1, exit);
            Assert.Contains("A lexicon can't be read", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
