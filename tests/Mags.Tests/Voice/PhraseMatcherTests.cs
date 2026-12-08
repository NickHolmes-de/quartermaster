using Mags.Voice.Phrases;

namespace Mags.Tests.Voice;

public sealed class PhraseMatcherTests
{
    public static TheoryData<string, string> EverySaying()
    {
        var data = new TheoryData<string, string>();
        foreach (var command in PhraseTable.Commands)
        {
            foreach (var saying in command.Variants.Prepend(command.Phrase))
            {
                data.Add(saying, command.Name);
            }
        }

        return data;
    }

    [Theory]
    [InlineData(" Deploy landing gear.", "Deploy landing gear.")]
    [InlineData("[BLANK_AUDIO] What's  my\tbalance? (wind blowing)", "What's my balance?")]
    [InlineData("*coughs*", "")]
    public void Shown_TakesOutTheMarkersAndRunsOfSpace_KeepingCaseAndPunctuation(string text, string shown) =>
        Assert.Equal(shown, PhraseMatcher.Shown(text));

    [Theory]
    [MemberData(nameof(EverySaying))]
    public void Match_EachPhraseAndVariant_GivesItsCommand(string saying, string name)
    {
        var commands = Assert.IsType<HeardCommands>(PhraseMatcher.Match(saying).Value);

        Assert.Equal(name, Assert.Single(commands.Phrases).Name);
    }

    [Theory]
    [InlineData(" Deploy landing gear.", "deploy_landing_gear")]
    [InlineData("Enable VTOL!", "enable_vtol")]
    [InlineData("Self-destruct.", "self_destruct")]
    [InlineData("Please, eject.", "eject")]
    [InlineData("Now toggle the lights?", null)]
    [InlineData("Now lights off, please.", "lights_off")]
    [InlineData("[BLANK_AUDIO] Gear up.", "retract_landing_gear")]
    [InlineData("Decoys now!", "launch_decoys")]
    [InlineData("Gear down now, please.", "deploy_landing_gear")]
    [InlineData("Now decoys now.", "launch_decoys")]
    [InlineData("Gear down, now.", "deploy_landing_gear")]
    [InlineData("All countermeasures!", "all_countermeasures")]
    [InlineData("Panic decoys!", null)]
    [InlineData("Dump decoys.", null)]
    public void Match_AsTheModelWritesIt_IsNormalised(string text, string? name)
    {
        var utterance = PhraseMatcher.Match(text);

        if (name is null)
        {
            Assert.IsType<Unmatched>(utterance.Value);
        }
        else
        {
            Assert.Equal(name, Assert.Single(Assert.IsType<HeardCommands>(utterance.Value).Phrases).Name);
        }
    }

    [Fact]
    public void Match_SeveralParts_GivesTheirCommandsInTheOrderSpoken()
    {
        var commands = Assert.IsType<HeardCommands>(PhraseMatcher.Match("Gear down, enable VTOL and then lights on then open the doors and decoys, and then chaff, then flares.").Value);

        Assert.Equal(
            ["deploy_landing_gear", "enable_vtol", "lights_on", "open_the_doors", "launch_decoys", "deploy_noise", "launch_decoys"],
            commands.Phrases.Select(p => p.Name));
    }

    [Theory]
    [InlineData("Deploy landing gears.")]
    [InlineData("Deploy the landing gear.")]
    [InlineData("Lights onn")]
    [InlineData("veto")]
    public void Match_ANearMiss_MatchesNothing(string text)
    {
        var unmatched = Assert.IsType<Unmatched>(PhraseMatcher.Match(text).Value);

        Assert.Equal(text, unmatched.Text);
        Assert.Equal(1, unmatched.Parts);
    }

    [Fact]
    public void Match_OnePartMatchingNothing_HandsOnTheWholeText()
    {
        const string text = "Lights on and what does deploy landing gear cost?";

        var unmatched = Assert.IsType<Unmatched>(PhraseMatcher.Match(text).Value);

        Assert.Equal(text, unmatched.Text);
        Assert.Equal(2, unmatched.Parts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[BLANK_AUDIO]")]
    [InlineData(" (wind blowing) ")]
    [InlineData("[MUSIC] *coughs* ...")]
    [InlineData(" you you you you you you you you")]
    [InlineData("You")]
    [InlineData("Thank you.")]
    [InlineData("Thanks for watching!")]
    public void Match_NoSpeech_IsDropped(string text)
    {
        Assert.IsType<NoSpeech>(PhraseMatcher.Match(text).Value);
    }

    [Theory]
    [InlineData("Confirm.", WholePhraseKind.Confirm)]
    [InlineData("Confirmed!", WholePhraseKind.Confirm)]
    [InlineData("Cancel, please.", WholePhraseKind.Cancel)]
    [InlineData("Mute callouts.", WholePhraseKind.MuteCallouts)]
    [InlineData("Be quiet.", WholePhraseKind.MuteCallouts)]
    [InlineData("Debrief session", WholePhraseKind.DebriefSession)]
    public void Match_AWholePhrase_GivesItsKind(string text, WholePhraseKind kind)
    {
        Assert.Equal(kind, Assert.IsType<HeardWholePhrase>(PhraseMatcher.Match(text).Value).Phrase.Kind);
    }

    [Fact]
    public void Match_AWholePhraseAsAPart_IsNoConfirmation()
    {
        Assert.IsType<Unmatched>(PhraseMatcher.Match("Eject and confirm.").Value);
    }

    [Fact]
    public void Unmatched_ToString_HoldsNoText()
    {
        Assert.DoesNotContain("hydrogen", new Unmatched("how much hydrogen", 1).ToString(), StringComparison.Ordinal);
    }
}
