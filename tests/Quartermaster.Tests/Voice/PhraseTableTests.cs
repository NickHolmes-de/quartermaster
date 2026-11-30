using Quartermaster.Game.Bindings;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.Voice;

public sealed class PhraseTableTests
{
    [Fact]
    public void Commands_EachActionIsInTheBindingsTable()
    {
        var actions = DefaultActions.All.Select(a => (a.ActionMap, a.Name)).ToHashSet();

        Assert.All(PhraseTable.Commands, c => Assert.Contains((c.ActionMap, c.Action), actions));
    }

    [Fact]
    public void Commands_EachActionIsOneCommand()
    {
        Assert.Equal(PhraseTable.Commands.Count, PhraseTable.Commands.Select(c => c.Action).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EverySaying_IsUniqueAcrossAllTheTables()
    {
        var sayings = PhraseTable.Commands.SelectMany(c => c.Variants.Prepend(c.Phrase))
            .Concat(PhraseTable.Confirmations.SelectMany(w => w.Variants.Prepend(w.Phrase)))
            .Concat(PhraseTable.AppPhrases.SelectMany(w => w.Variants.Prepend(w.Phrase)))
            .ToList();

        Assert.Equal(sayings.Count, sayings.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void EverySaying_IsAsTheMatcherNormalisesIt()
    {
        var sayings = PhraseTable.Commands.SelectMany(c => c.Variants.Prepend(c.Phrase))
            .Concat(PhraseTable.Confirmations.SelectMany(w => w.Variants.Prepend(w.Phrase)))
            .Concat(PhraseTable.AppPhrases.SelectMany(w => w.Variants.Prepend(w.Phrase)));

        // A saying with a comma or a separator in it could never match as one part.
        Assert.All(sayings, s =>
        {
            Assert.Equal(PhraseMatcher.Normalise(s), s);
            Assert.DoesNotContain(",", s, StringComparison.Ordinal);
            Assert.DoesNotContain(" and ", $" {s} ", StringComparison.Ordinal);
            Assert.DoesNotContain(" then ", $" {s} ", StringComparison.Ordinal);
            Assert.False(s.StartsWith("now ", StringComparison.Ordinal) || s.StartsWith("please", StringComparison.Ordinal) || s.EndsWith("please", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Destructive_IsMarkedWhereverItsActionAppears()
    {
        Assert.All(PhraseTable.Commands, c => Assert.Equal(PhraseTable.DestructiveActions.Contains(c.Action), c.Destructive));
        Assert.Equal(["eject", "self destruct"], PhraseTable.Commands.Where(c => c.Destructive).Select(c => c.Phrase));
    }

    [Fact]
    public void Prompt_HoldsEveryPhraseAndFitsTheDecodersPrompt()
    {
        var prompt = PhraseTable.Prompt;

        Assert.All(PhraseTable.Commands, c => Assert.Contains(c.Phrase, prompt, StringComparison.Ordinal));
        Assert.Contains("chaff", prompt, StringComparison.Ordinal);
        Assert.Contains("Everus Harbor", prompt, StringComparison.Ordinal);

        // whisper.cpp keeps at most 224 tokens of a prompt, and a token is about four characters of English.
        Assert.InRange(prompt.Length, 1, 224 * 3);
    }

    [Fact]
    public void Name_IsThePhraseWithUnderscores()
    {
        Assert.Equal("deploy_landing_gear", PhraseTable.Commands[0].Name);
    }
}
