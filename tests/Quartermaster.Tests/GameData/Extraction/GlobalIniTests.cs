using System.Text;
using Quartermaster.GameData.Extraction;

namespace Quartermaster.Tests.GameData.Extraction;

public class GlobalIniTests
{
    private static readonly string NextLine = ((char)0x85).ToString();
    private static readonly string LineSeparator = ((char)0x2028).ToString();
    private static readonly string ParagraphSeparator = ((char)0x2029).ToString();

    private static GlobalIni Parse(string text) => GlobalIni.Parse([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)]);

    [Fact]
    public void Resolve_AFileWithABomAndMixedLineEnds_ReadsEachLine()
    {
        var ini = Parse(
            "Stanton1b=microTech\r\nPyro5= Bloom \nTerra=Terra Prime" + NextLine + "Nyx=Nyx" + LineSeparator +
            "Delamar=Délamar" + ParagraphSeparator + "Orison=Orison\fLast=last");

        Assert.Equal("microTech", ini.Resolve("@Stanton1b"));
        Assert.Equal("Bloom", ini.Resolve("@Pyro5"));
        Assert.Equal("Terra Prime", ini.Resolve("@Terra"));
        Assert.Equal("Nyx", ini.Resolve("@Nyx"));
        Assert.Equal("Délamar", ini.Resolve("@Delamar"));
        Assert.Equal("Orison", ini.Resolve("@Orison"));
        Assert.Equal("last", ini.Resolve("@Last"));
    }

    [Fact]
    public void Resolve_KeysWithSuffixesCaseAndSpaces_MatchAsTheGameDoes()
    {
        var ini = Parse(" ASD_01,P=first\nasd_01=second\nEmpty=  \n=no key\nNoEquals\n");

        Assert.Equal("first", ini.Resolve("@asd_01"));
        Assert.Equal("first", ini.Resolve("@ASD_01"));
        Assert.Null(ini.Resolve("@Empty"));
        Assert.Null(ini.Resolve("@Missing"));
        Assert.Null(ini.Resolve("ASD_01"));
    }
}
