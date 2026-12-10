using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class LexiconTests
{
    private static readonly Lexicon Words = new(["contract", "run", "done", "at", "a", "b", "c", "x", "isn't", "Lorville"]);

    [Fact]
    public void Prepare_KeepsKnownWords_AndSpellsOutTheRest()
    {
        var prepared = Words.Prepare("Contract run done at Xbc.", out var spelled);

        Assert.Equal("Contract run done at X b c.", prepared);
        Assert.Equal(1, spelled);
    }

    [Fact]
    public void Prepare_LooksWordsUpWithoutCase_AndKeepsApostrophes()
    {
        var prepared = Words.Prepare("ISN'T lorville done", out var spelled);

        Assert.Equal("ISN'T lorville done", prepared);
        Assert.Equal(0, spelled);
    }

    [Fact]
    public void Prepare_LeavesOutALetterNoLexiconHas()
    {
        var prepared = Words.Prepare("run zq", out var spelled);

        Assert.Equal("run ", prepared);
        Assert.Equal(1, spelled);
    }

    [Fact]
    public void Unknown_SplitsAsPrepareDoes_AndLowersEachWord()
    {
        var unknown = Words.Unknown("Contract run done at Xbc, Isn't Kel'tar.");

        Assert.Equal(["xbc", "kel'tar"], unknown);
    }

    [Fact]
    public void HasWord_IsFalseForPunctuationAlone()
    {
        Assert.False(Lexicon.HasWord(" . , "));
        Assert.True(Lexicon.HasWord("done."));
    }

    [Fact]
    public void Read_TakesEachLinesFirstWord()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, ["hello h ə l ˈO", "aUEC ˌA j ˌuː", string.Empty]);

            var lexicon = Lexicon.Read(path);

            Assert.Equal(2, lexicon.Count);
            Assert.True(lexicon.Knows("auec"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// The words the app says that Kokoro's lexicon lacks, the game's and the clips' (docs/voice-speaking.md "The Speaking Voice"), each in the game's lexicon, so that a word the app is known
    /// to say is spoken, not spelled out. A word found missing is added here and to the file together.
    /// </summary>
    [Theory]
    [InlineData("aUEC")]
    [InlineData("Stanton")]
    [InlineData("Lorville")]
    [InlineData("Everus")]
    [InlineData("ArcCorp")]
    [InlineData("microTech")]
    [InlineData("Babbage")]
    [InlineData("Tressler")]
    [InlineData("Baijini")]
    [InlineData("callouts")]
    [InlineData("answers")]
    [InlineData("asks")]
    [InlineData("carries")]
    [InlineData("includes")]
    [InlineData("instructions")]
    [InlineData("items")]
    [InlineData("plants")]
    [InlineData("ship's")]
    [InlineData("fullstop")]
    [InlineData("km")]
    [InlineData("SCU")]
    [InlineData("loadout")]
    [InlineData("dropship")]
    [InlineData("powerplant")]
    [InlineData("PowerBolt")]
    [InlineData("gatlings")]
    [InlineData("CF")]
    [InlineData("GT")]
    [InlineData("Tek")]
    [InlineData("Aopoa")]
    [InlineData("Greycat")]
    [InlineData("Kruger")]
    [InlineData("Vanduul")]
    [InlineData("Esperia")]
    [InlineData("Heartseeker")]
    [InlineData("Starlifter")]
    [InlineData("Yellowjacket")]
    [InlineData("Tiburon")]
    [InlineData("Mk")]
    [InlineData("MPUV")]
    [InlineData("Quantainium")]
    [InlineData("Lindinium")]
    [InlineData("Janalite")]
    [InlineData("Riccite")]
    [InlineData("Stileron")]
    [InlineData("Levski")]
    [InlineData("Orbituary")]
    [InlineData("Ruptura")]
    [InlineData("Vatra")]
    [InlineData("Monox")]
    [InlineData("Castra")]
    [InlineData("Datacenter")]
    [InlineData("Shepherd's")]
    [InlineData("Humboldt")]
    [InlineData("PYR")]
    public void GameLexicon_HoldsTheWordsKokoroLacks(string word) =>
        Assert.True(GameLexicon().Knows(word));

    [Fact]
    public void GameLexicon_EachLineIsAWordAndSymbols()
    {
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, SynthesisFiles.GameLexicon)))
        {
            var parts = line.Split(' ');
            Assert.True(parts.Length > 1, line);
            Assert.Equal(parts[0].ToLowerInvariant(), parts[0]);
            Assert.All(parts.Skip(1), symbol => Assert.Single(symbol));
        }
    }

    private static Lexicon GameLexicon() => Lexicon.Read(Path.Combine(AppContext.BaseDirectory, SynthesisFiles.GameLexicon));
}
