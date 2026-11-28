using Quartermaster.Reports;

namespace Quartermaster.Tests.Reports;

/// <summary>GAME-13: text from the game must not steer the terminal.</summary>
public class ConsoleTextTests
{
    [Theory]
    [InlineData("Plain Station", "Plain Station")]
    [InlineData("Nyx — Levski 'Quoted' ü", "Nyx — Levski 'Quoted' ü")]
    [InlineData("a\u001b[2Jb", "a?[2Jb")]
    [InlineData("a\u001b]52;c;ZGF0YQ==\u0007b", "a?]52;c;ZGF0YQ==?b")]
    [InlineData("a\u009b2Jb", "a?2Jb")]
    [InlineData("a\r\nb\tc\0d", "a??b?c?d")]
    public void Clean_ReplacesEveryControlAndBidirectionalCharacter(string text, string expected) =>
        Assert.Equal(expected, ConsoleText.Clean(text));

    /// <summary>Bidirectional controls and the line and paragraph separators, by code point so that no such character sits in this file.</summary>
    [Theory]
    [InlineData(0x202A)]
    [InlineData(0x202B)]
    [InlineData(0x202C)]
    [InlineData(0x202D)]
    [InlineData(0x202E)]
    [InlineData(0x2066)]
    [InlineData(0x2067)]
    [InlineData(0x2068)]
    [InlineData(0x2069)]
    [InlineData(0x200E)]
    [InlineData(0x200F)]
    [InlineData(0x061C)]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    public void Clean_ReplacesABidirectionalControlAndASeparator(int codePoint)
    {
        var text = "a" + char.ConvertFromUtf32(codePoint) + "b";

        Assert.Equal("a?b", ConsoleText.Clean(text));
    }

    [Fact]
    public void Clean_NullOrEmpty_IsEmpty()
    {
        Assert.Equal(string.Empty, ConsoleText.Clean(null));
        Assert.Equal(string.Empty, ConsoleText.Clean(string.Empty));
    }

    [Fact]
    public void Clean_NoCharacterOfTheResultIsAControl()
    {
        var every = new string([.. Enumerable.Range(0, 0x3000).Select(code => (char)code)]);

        var clean = ConsoleText.Clean(every);

        Assert.DoesNotContain(clean, character => char.IsControl(character) || character == (char)0x202E || character == (char)0x2066 || character == (char)0x200F);
        Assert.Equal(every.Length, clean.Length);
    }
}
