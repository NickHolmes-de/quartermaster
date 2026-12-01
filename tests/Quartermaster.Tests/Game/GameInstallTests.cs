using Quartermaster.Game;

namespace Quartermaster.Tests.Game;

public class GameInstallTests
{
    private const string Install = @"C:\Program Files\Roberts Space Industries\StarCitizen";

    [Theory]
    [InlineData("LIVE")]
    [InlineData("PTU")]
    public void FromExecutable_TheGamesPath_GivesTheChannelsFolderAndTheChannel(string channel)
    {
        var install = GameInstall.FromExecutable($@"{Install}\{channel}\Bin64\StarCitizen.exe");

        Assert.Equal(new GameInstall($@"{Install}\{channel}", channel), install);
    }

    [Fact]
    public void FromExecutable_AChannelInLowerCase_GivesItInCapitals()
    {
        var install = GameInstall.FromExecutable(@"D:\Games\StarCitizen\Tech-Preview\bin64\starcitizen.exe");

        Assert.Equal(new GameInstall(@"D:\Games\StarCitizen\Tech-Preview", "TECH-PREVIEW"), install);
    }

    [Theory]
    [InlineData(@"C:\Games\StarCitizen\LIVE\StarCitizen.exe")]
    [InlineData(@"C:\Games\StarCitizen\LIVE\Bin64\StarCitizen_Launcher.exe")]
    [InlineData(@"Bin64\StarCitizen.exe")]
    public void FromExecutable_APathOfAnotherShape_GivesNull(string path)
    {
        Assert.Null(GameInstall.FromExecutable(path));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Roberts Space Industries\StarCitizen\LIVE", "LIVE")]
    [InlineData(@"C:\Program Files\Roberts Space Industries\StarCitizen\PTU\", "PTU")]
    [InlineData(@"C:\Program Files\Roberts Space Industries\StarCitizen\PTU\Bin64", "PTU")]
    [InlineData(@" C:\Program Files\Roberts Space Industries\StarCitizen\LIVE\Bin64\StarCitizen.exe ", "LIVE")]
    [InlineData("C:/Program Files/Roberts Space Industries/StarCitizen/PTU/Bin64", "PTU")]
    [InlineData(@"C:\Program Files\Roberts Space Industries\\StarCitizen\LIVE\Bin64\StarCitizen.exe", "LIVE")]
    public void FromSetting_AChannelsFolderItsBinOrItsExecutable_GivesTheChannelsFolder(string path, string channel)
    {
        var install = GameInstall.FromSetting(path);

        Assert.Equal(new GameInstall($@"{Install}\{channel}", channel), install);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\Games\StarCitizen\LIVE\StarCitizen_Launcher.exe")]
    public void FromSetting_NoFolder_GivesNull(string? path)
    {
        Assert.Null(GameInstall.FromSetting(path));
    }
}
