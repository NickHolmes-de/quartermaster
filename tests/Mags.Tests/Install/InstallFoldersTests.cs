using Mags.Install;

namespace Mags.Tests.Install;

public sealed class InstallFoldersTests
{
    private const string Data = @"C:\Users\Player\AppData\Local\Mags";

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Local\MagsApp\current", @"C:\Users\Player\AppData\Local\MagsApp")]
    [InlineData(@"C:\Users\Player\AppData\Local\MagsApp\current\", @"C:\Users\Player\AppData\Local\MagsApp")]
    [InlineData(@"C:\Users\Player\AppData\Local\MagsApp\CURRENT", @"C:\Users\Player\AppData\Local\MagsApp")]
    [InlineData(@"C:\Dev\quartermaster\artifacts\publish", @"C:\Dev\quartermaster\artifacts\publish")]
    [InlineData(@"C:\Dev\quartermaster\artifacts\publish\", @"C:\Dev\quartermaster\artifacts\publish")]
    public void Root_IsCurrentsParentOrTheExecutablesFolder(string executableFolder, string root) =>
        Assert.Equal(root, InstallFolders.Root(executableFolder));

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Local\Mags\current")]
    [InlineData(@"C:\Users\Player\AppData\Local\Mags\current\")]
    [InlineData(@"C:\Users\Player\AppData\Local\mags")]
    public void Check_TheDataFolderIsTheRoot_Refuses(string executableFolder) => AssertRefused(executableFolder);

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Local\current")]
    [InlineData(@"C:\Users\Player\AppData\Local")]
    [InlineData(@"C:\Users\Player\AppData")]
    [InlineData(@"C:\")]
    public void Check_TheDataFolderInsideTheRoot_Refuses(string executableFolder) => AssertRefused(executableFolder);

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Local\Mags\App\current")]
    [InlineData(@"C:\Users\Player\AppData\Local\Mags\App")]
    [InlineData(@"C:\Users\Player\AppData\Local\Mags\cache")]
    public void Check_TheDataFolderHoldingTheRoot_Refuses(string executableFolder) => AssertRefused(executableFolder);

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Local\MagsApp\current")]
    [InlineData(@"C:\Users\Player\AppData\Local\Magsy")]
    [InlineData(@"D:\Mags\current")]
    [InlineData(@"C:\Dev\quartermaster\artifacts\publish")]
    public void Check_TheFoldersApart_Passes(string executableFolder)
    {
        var told = new List<string>();

        Assert.True(InstallFolders.Check(Data, executableFolder, told.Add));

        Assert.Empty(told);
    }

    private static void AssertRefused(string executableFolder)
    {
        var told = new List<string>();

        Assert.False(InstallFolders.Check(Data, executableFolder, told.Add));

        var text = Assert.Single(told);
        Assert.Equal(InstallFolders.Refusal, text);
        Assert.DoesNotContain(@"\", text, StringComparison.Ordinal);
    }
}
