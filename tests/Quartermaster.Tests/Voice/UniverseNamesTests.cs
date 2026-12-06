using Quartermaster.ConsoleCommands;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

/// <summary>
/// The line of the universe's names the player's words hold (ADR 0039): how a name is matched, what the line holds, and
/// its read over the made-up store.
/// </summary>
public sealed class UniverseNamesTests
{
    private static UniverseNames Names(params HeldName[] held) => new(held);

    private static HeldName Component(string name, string type = "PowerPlant") => new(name, "components", type);

    private static HeldName Item(string name, string type = "PowerPlant") => new(name, "items", type);

    private static HeldName Ship(string name) => new(name, "ships", null);

    [Fact]
    public void Line_AWholeWord_CaseIgnored_NamesItsViewsAndType()
    {
        var names = Names(Component("Tempest"), Item("Tempest"), Component("Fierell"), Item("Fierell"), Ship("Cutlass Black"));

        var line = names.Line("how much more power does the TEMPEST put out than the fierell");

        Assert.Equal("Names the books hold: \"Tempest\" is a PowerPlant in components and items; \"Fierell\" is a PowerPlant in components and items.", line);
    }

    [Fact]
    public void Line_APossessive_MatchesItsName()
    {
        Assert.Equal("Names the books hold: \"Tempest\" is a PowerPlant in components.", Names(Component("Tempest")).Line("what are the Tempest's stats"));
    }

    [Fact]
    public void Line_PartOfAWord_MatchesNothing()
    {
        Assert.Null(Names(Component("Tempest"), Ship("Cutlass Black")).Line("a tempestuous cutlassing"));
    }

    [Fact]
    public void Line_AWordOfALongerName_MatchesTheName()
    {
        var names = Names(Ship("Anvil F7C-M Super Hornet"), Ship("Cutlass Black"));

        Assert.Equal("Names the books hold: \"Anvil F7C-M Super Hornet\" is a ship in ships.", names.Line("my super hornet is underpowered"));
    }

    [Fact]
    public void NamesSent_GivesTheLinesNamesAsHeld_InItsOrder()
    {
        var names = Names(Component("Tempest"), Item("Tempest"), Ship("Anvil F7C-M Super Hornet"), Ship("Cutlass Black"));

        Assert.Equal(["Anvil F7C-M Super Hornet", "Tempest"], names.NamesSent("does my super hornet carry a tempest"));
    }

    [Fact]
    public void NamesSent_NoNameSaid_GivesNone()
    {
        Assert.Empty(Names(Component("Tempest")).NamesSent("how much did I make"));
    }

    [Fact]
    public void Line_AWordShorterThanThreeLetters_MatchesNothingOnItsOwn()
    {
        Assert.Null(Names(Ship("Anvil F7C-M Super Hornet")).Line("m"));
    }

    [Fact]
    public void Line_AWordOfMoreThanFourNames_GivesNothing()
    {
        var names = Names(Component("Ward Shield", "Shield"), Component("Aegis Shield", "Shield"), Component("Bastion Shield", "Shield"),
            Component("Palisade Shield", "Shield"), Component("Rampart Shield", "Shield"));

        Assert.Null(names.Line("how are my shield's doing"));
    }

    [Fact]
    public void Line_AWordOfMoreThanFourNames_StillGivesANameSaidWhole()
    {
        var names = Names(Component("Ward Shield", "Shield"), Component("Aegis Shield", "Shield"), Component("Bastion Shield", "Shield"),
            Component("Palisade Shield", "Shield"), Component("Rampart Shield", "Shield"), Component("Shield", "Shield"));

        Assert.Equal("Names the books hold: \"Ward Shield\" is a Shield in components.", names.Line("is the ward shield any good"));
    }

    [Fact]
    public void Line_AWordOfFourNames_GivesEach()
    {
        var names = Names(Component("Ward Shield", "Shield"), Component("Aegis Shield", "Shield"), Component("Bastion Shield", "Shield"),
            Component("Palisade Shield", "Shield"));

        var line = names.Line("which shield");

        Assert.NotNull(line);
        Assert.Equal(4, line.Split("; ").Length);
    }

    [Fact]
    public void Line_AtMostFourNames_ThoseSaidWholeFirst_InTheOrderSaid()
    {
        var names = Names(Component("Regulus"), Component("Fierell"), Component("Tempest"), Component("Maelstrom"), Ship("Cutlass Black"));

        var line = names.Line("regulus fierell tempest maelstrom or a cutlass black");

        // The Cutlass Black, said whole, goes before the Maelstrom, said fourth of the single words.
        Assert.Equal(
            "Names the books hold: \"Regulus\" is a PowerPlant in components; \"Fierell\" is a PowerPlant in components; "
            + "\"Tempest\" is a PowerPlant in components; \"Cutlass Black\" is a ship in ships.",
            line);
    }

    [Fact]
    public void Line_ANameInTwoViews_NamesBoth_WithEachType()
    {
        var names = Names(Ship("Nomad"), Component("Nomad", "Shield"), Item("Nomad", "Shield"));

        Assert.Equal("Names the books hold: \"Nomad\" is a ship in ships, and a Shield in components and items.", names.Line("the nomad"));
    }

    [Fact]
    public void Line_AnItemWithNoType_SaysOnlyItsView_AndATypeOfAVowel_TakesAn()
    {
        var names = Names(new HeldName("Field Helmet", "items", null), new HeldName("Odin Vest", "items", "Armor"));

        Assert.Equal("Names the books hold: \"Field Helmet\" is in items; \"Odin Vest\" is an Armor in items.", names.Line("field helmet or odin vest"));
    }

    [Fact]
    public void Line_AnEmptyType_IsSaidAsNone()
    {
        Assert.Equal("Names the books hold: \"Field Helmet\" is in items.", Names(new HeldName("Field Helmet", "items", " ")).Line("field helmet"));
    }

    [Fact]
    public void Line_NoNameSaid_IsNull()
    {
        Assert.Null(Names(Component("Tempest"), Ship("Cutlass Black")).Line("what did mining make this month"));
        Assert.Null(UniverseNames.None.Line("tempest"));
    }

    [Fact]
    public void Read_OverTheMadeUpStore_GivesTheTempestAndTheFierell_AndTheIdris()
    {
        using var store = new MadeUpStore();

        var names = UniverseNames.Read(store.Connection);

        Assert.Equal(
            "Names the books hold: \"Tempest\" is a PowerPlant in components and items; \"Fierell\" is a PowerPlant in components and items.",
            names.Line("how much more power does the Tempest put out than the Fierell"));
        Assert.Equal("Names the books hold: \"Aegis Idris-P\" is a ship in ships.", names.Line("how are the shields on a stock Idris"));
    }

    [Fact]
    public void Line_HoldsNoFigure_TheNamesDont()
    {
        using var store = new MadeUpStore();
        var names = UniverseNames.Read(store.Connection);

        var line = names.Line("my super hornet, the tempest, the fierell and the idris");

        Assert.NotNull(line);
        var quoted = string.Join(" ", line.Split('"').Where((_, i) => i % 2 == 1));
        Assert.Equal(NumberCheck.Numbers(quoted), NumberCheck.Numbers(line));
        Assert.Contains("7", quoted, StringComparison.Ordinal);
    }
}
