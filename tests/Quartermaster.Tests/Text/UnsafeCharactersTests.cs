using Quartermaster.Text;

namespace Quartermaster.Tests.Text;

public class UnsafeCharactersTests
{
    private static readonly string Escape = ((char)0x1B).ToString();
    private static readonly string Bell = ((char)0x07).ToString();
    private static readonly string RightToLeftOverride = ((char)0x202E).ToString();
    private static readonly string ZeroWidthSpace = ((char)0x200B).ToString();
    private static readonly string LineSeparator = ((char)0x2028).ToString();

    public static TheoryData<string, string> Texts => new()
    {
        { "Everus Harbor", "Everus Harbor" },
        { $"{Escape}[2JEverus{RightToLeftOverride} Harbor{Bell}", "[2JEverus Harbor" },
        { ZeroWidthSpace + ZeroWidthSpace, string.Empty },
        { $"a{LineSeparator}b{LineSeparator}c", "abc" },
        { string.Empty, string.Empty },
    };

    [Theory]
    [MemberData(nameof(Texts))]
    public void Remove_TextWithTheCharacters_KeepsTheRunsBetweenThem(string text, string kept)
    {
        Assert.Equal(kept, UnsafeCharacters.Remove(text));
        Assert.Equal(kept, UnsafeCharacters.Remove(text.AsSpan()));
    }

    [Fact]
    public void Remove_TextWithNone_IsTheSameString()
    {
        const string text = "Lorville";

        Assert.Same(text, UnsafeCharacters.Remove(text));
    }
}
