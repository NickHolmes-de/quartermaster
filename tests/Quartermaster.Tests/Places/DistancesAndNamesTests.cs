using Quartermaster.Places;

namespace Quartermaster.Tests.Places;

public class DistancesAndNamesTests
{
    [Theory]
    [InlineData(780_000, "780 km")]
    [InlineData(1_234_000, "1,200 km")]
    [InlineData(15_678_000, "16,000 km")]
    [InlineData(99_600, "100 km")]
    [InlineData(350, "0.35 km")]
    [InlineData(1.2e9, "1.2 million km")]
    [InlineData(2.46e10, "25 million km")]
    [InlineData(0, "0 km")]
    public void Kilometres_ADistance_IsTwoSignificantFigures(double metres, string spoken)
    {
        Assert.Equal(spoken, Distances.Kilometres(metres));
    }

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
