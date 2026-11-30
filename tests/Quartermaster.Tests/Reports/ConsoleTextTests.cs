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
    [InlineData(0x200B)]
    [InlineData(0x200C)]
    [InlineData(0x200D)]
    [InlineData(0x2060)]
    [InlineData(0x2062)]
    [InlineData(0x2064)]
    [InlineData(0xFFF9)]
    [InlineData(0xFFFA)]
    [InlineData(0xFFFB)]
    [InlineData(0x0000)]
    [InlineData(0x001F)]
    [InlineData(0x007F)]
    [InlineData(0x009F)]
    public void Clean_ReplacesABidirectionalControlAndASeparator(int codePoint)
    {
        var text = "a" + char.ConvertFromUtf32(codePoint) + "b";

        Assert.Equal("a?b", ConsoleText.Clean(text));
    }

    /// <summary>The neighbours of each range cleaned, which stay as they are.</summary>
    [Theory]
    [InlineData(0x0020)]
    [InlineData(0x00A0)]
    [InlineData(0x200A)]
    [InlineData(0x2010)]
    [InlineData(0x2065)]
    [InlineData(0xFFF8)]
    [InlineData(0xFFFC)]
    public void Clean_KeepsTheCharactersBesideTheRanges(int codePoint)
    {
        var text = "a" + char.ConvertFromUtf32(codePoint) + "b";

        Assert.Equal(text, ConsoleText.Clean(text));
    }

    [Fact]
    public void Clean_TextWithNothingToClean_IsReturnedAsItIs()
    {
        var text = new string([.. "Nyx Levski é ü"]);

        Assert.Same(text, ConsoleText.Clean(text));
    }

    /// <summary>
    /// The sources of the class and of the ranges it cleans are printable ASCII and line breaks only, so that a reviewer
    /// sees every character it cleans.
    /// </summary>
    [Theory]
    [InlineData("Quartermaster", "Reports", "ConsoleText.cs")]
    [InlineData("Quartermaster.Core", "Text", "UnsafeCharacters.cs")]
    public void Source_HoldsNoLiteralInvisibleCharacter(string project, string folder, string file)
    {
        var source = File.ReadAllText(Path.Combine(Root(), "src", project, folder, file));

        Assert.DoesNotContain(source, character => character > '~' || (character < ' ' && character is not ('\r' or '\n')));
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Quartermaster.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new DirectoryNotFoundException("The repo's root is not above the tests.");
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
