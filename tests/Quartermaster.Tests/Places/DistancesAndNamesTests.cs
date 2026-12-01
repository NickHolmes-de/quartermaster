using Quartermaster.Places;

namespace Quartermaster.Tests.Places;

public class DistancesAndNamesTests
{
    [Theory]
    [InlineData("Shepherd's Rest", "shepherds rest")]
    [InlineData("Pyro III", "pyro 3")]
    [InlineData("Café-Noir  Station", "cafe noir station")]
    [InlineData("ARC-L1 Wide Forest", "arc l1 wide forest")]
    public void Normalise_AName_IsLowerCaseWithoutAccentsApostrophesOrNumerals(string name, string normalised)
    {
        Assert.Equal(normalised, PlaceNames.Normalise(name));
    }

    [Theory]
    [InlineData("shepherds rest", "shepards rest", 2)]
    [InlineData("abcd", "abdc", 1)]
    [InlineData("abc", "abc", 0)]
    [InlineData("kitten", "sitting", -1)]
    public void Distance_TwoNames_IsDamerauLevenshteinWithinTheLimit(string a, string b, int expected)
    {
        Assert.Equal(expected, PlaceNames.Distance(a, b, 2));
    }
}
