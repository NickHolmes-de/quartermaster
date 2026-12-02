using System.Runtime.InteropServices;
using Quartermaster.Voice.Commands;
using Quartermaster.Voice.Native;
using Quartermaster.Voice.Phrases;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.Voice;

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
    /// The words the app says that Kokoro's lexicon lacks, the game's and the clips' (ADR 0015), each in the game's lexicon, so that a word the app is known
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

        // CommandRunner logs a command Windows or the game refused as "refused": a word of the log, not a clip.
        Assert.Equal(["CommandRunner.cs: refused"], found);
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

/// <summary>The structs of sherpa-onnx 2.0.3's <c>c-api.h</c>, whose sizes and offsets must be the header's on x64.</summary>
public sealed class SherpaLayoutTests
{
    [Fact]
    public void TheConfiguration_HasTheHeadersLayout()
    {
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.VitsConfig>());
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.MatchaConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.KokoroConfig>());
        Assert.Equal(48, Marshal.SizeOf<SherpaMethods.KittenConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.ZipvoiceConfig>());
        Assert.Equal(64, Marshal.SizeOf<SherpaMethods.PocketConfig>());
        Assert.Equal(56, Marshal.SizeOf<SherpaMethods.SupertonicConfig>());
        Assert.Equal(424, Marshal.SizeOf<SherpaMethods.ModelConfig>());
        Assert.Equal(456, Marshal.SizeOf<SherpaMethods.TtsConfig>());
        Assert.Equal(104, Marshal.SizeOf<SherpaMethods.GenerationConfig>());
    }

    [Fact]
    public void TheFieldsSet_AreAtTheHeadersOffsets()
    {
        Assert.Equal(56, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.NumThreads)));
        Assert.Equal(60, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Debug)));
        Assert.Equal(64, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Provider)));
        Assert.Equal(128, Offset<SherpaMethods.ModelConfig>(nameof(SherpaMethods.ModelConfig.Kokoro)));
        Assert.Equal(32, Offset<SherpaMethods.KokoroConfig>(nameof(SherpaMethods.KokoroConfig.LengthScale)));
        Assert.Equal(48, Offset<SherpaMethods.KokoroConfig>(nameof(SherpaMethods.KokoroConfig.Lexicon)));
        Assert.Equal(432, Offset<SherpaMethods.TtsConfig>(nameof(SherpaMethods.TtsConfig.MaxNumSentences)));
        Assert.Equal(448, Offset<SherpaMethods.TtsConfig>(nameof(SherpaMethods.TtsConfig.SilenceScale)));
        Assert.Equal(8, Offset<SherpaMethods.GenerationConfig>(nameof(SherpaMethods.GenerationConfig.Sid)));
    }

    private static int Offset<T>(string field) => (int)Marshal.OffsetOf<T>(field);
}
