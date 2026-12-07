using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

/// <summary>The definitions are made up, in the game's pattern.</summary>
public class ContractDefinitionTests
{
    [Theory]
    [InlineData("Example_Bounty_Nyx_Hard", "Example")]
    [InlineData("Example", "Example")]
    [InlineData("_Bounty", null)]
    [InlineData(null, null)]
    public void Giver_IsTheFirstPart(string? definition, string? giver)
    {
        Assert.Equal(giver, ContractDefinition.Giver(definition));
    }

    [Theory]
    [InlineData("Example_Bounty_Nyx_Hard", "Hard")]
    [InlineData("Example_Bounty_VeryHard_Nyx", "VeryHard")]
    [InlineData("Example_Delivery_Easy_Super", "Super")]
    [InlineData("Example_Delivery_Nyx", null)]
    [InlineData("Hard_Delivery", null)]
    [InlineData("Example_hard", null)]
    [InlineData(null, null)]
    public void Difficulty_IsTheLastPartAfterTheFirstThatNamesOne(string? definition, string? difficulty)
    {
        Assert.Equal(difficulty, ContractDefinition.Difficulty(definition));
    }
}
