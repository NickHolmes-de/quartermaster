using Mags.App;
using Mags.Logging;
using Mags.Protocol;

namespace Mags.Tests.App;

public sealed class GameFolderCheckTests
{
    private const string Live = @"D:\Games\StarCitizen\LIVE";

    // Made-up links and drives: each link's final target, and each drive's type, by its root.
    private readonly Dictionary<string, string> _links = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DriveType> _drives = new(StringComparer.OrdinalIgnoreCase)
    {
        [@"C:\"] = DriveType.Fixed,
        [@"D:\"] = DriveType.Fixed,
        [@"E:\"] = DriveType.Removable,
        [@"N:\"] = DriveType.Network,
        [@"R:\"] = DriveType.CDRom,
    };

    private GameFolderCheck Check => new(path => _links.GetValueOrDefault(path), root => _drives.GetValueOrDefault(root, DriveType.NoRootDirectory));

    [Theory]
    [InlineData(Live)]
    [InlineData(@"D:\Games\StarCitizen\LIVE\")]
    [InlineData(@"D:\Games\StarCitizen\LIVE\Bin64")]
    [InlineData(@"D:\Games\StarCitizen\LIVE\Bin64\StarCitizen.exe")]
    [InlineData(@"E:\StarCitizen\PTU")]
    [InlineData(@"  D:\Games\StarCitizen\LIVE  ")]
    public void Problem_AChannelsFolderOnALocalDrive_IsNone(string folder)
    {
        Assert.Null(Check.Problem(folder));
    }

    [Theory]
    [InlineData(@"\\host\share\StarCitizen\LIVE")]
    [InlineData(@"//host/share/StarCitizen/LIVE")]
    [InlineData(@"\\?\D:\Games\StarCitizen\LIVE")]
    [InlineData(@"\\.\D:\Games\StarCitizen\LIVE")]
    [InlineData(@"\\?\UNC\host\share\StarCitizen\LIVE")]
    [InlineData(@"N:\StarCitizen\LIVE")]
    [InlineData(@"R:\StarCitizen\LIVE")]
    [InlineData(@"Q:\StarCitizen\LIVE")]
    [InlineData(@"StarCitizen\LIVE")]
    [InlineData(@"D:StarCitizen\LIVE")]
    [InlineData(@"\StarCitizen\LIVE")]
    [InlineData(@"D:\Games"" --game-folder ""C:\StarCitizen\LIVE")]
    [InlineData(@"D:\Games\Star|Citizen\LIVE")]
    public void Problem_NotOnALocalDrive_IsNotOnThisPc(string folder)
    {
        Assert.Equal(GameFolderProblem.NotOnThisPc, Check.Problem(folder));
    }

    [Fact]
    public void Problem_ADrivesRoot_IsNoChannelFolder()
    {
        Assert.Equal(GameFolderProblem.NoChannelFolder, Check.Problem(@"D:\"));
    }

    [Fact]
    public void Problem_ALinkToAnotherHost_IsNotOnThisPc()
    {
        _links[@"D:\Games"] = @"\\host\share\Games";

        Assert.Equal(GameFolderProblem.NotOnThisPc, Check.Problem(Live));
    }

    [Fact]
    public void Problem_ALinkToANetworkDrive_IsNotOnThisPc()
    {
        _links[@"D:\Games\StarCitizen"] = @"N:\StarCitizen";

        Assert.Equal(GameFolderProblem.NotOnThisPc, Check.Problem(Live));
    }

    [Fact]
    public void Problem_ALinkWhoseTargetHoldsALinkToAnotherHost_IsNotOnThisPc()
    {
        _links[@"D:\Games"] = @"C:\Mirror\Games";
        _links[@"C:\Mirror"] = @"\\host\share\Mirror";

        Assert.Equal(GameFolderProblem.NotOnThisPc, Check.Problem(Live));
    }

    [Fact]
    public void Problem_ALinkToAnotherLocalDrive_IsNone()
    {
        _links[@"D:\Games"] = @"E:\Games";

        Assert.Null(Check.Problem(Live));
    }

    [Fact]
    public void Problem_ALoopOfLinks_IsNotOnThisPc()
    {
        _links[@"D:\Games"] = @"C:\Loop";
        _links[@"C:\Loop"] = @"D:\Games";

        Assert.Equal(GameFolderProblem.NotOnThisPc, Check.Problem(Live));
    }

    [Fact]
    public void Problem_ALinkThatCantBeRead_IsNotOnThisPc()
    {
        var check = new GameFolderCheck(_ => throw new UnauthorizedAccessException(), root => DriveType.Fixed);

        Assert.Equal(GameFolderProblem.NotOnThisPc, check.Problem(Live));
    }

    [Theory]
    [InlineData(@"\\?\D:\Games", @"D:\Games")]
    [InlineData(@"\??\D:\Games", @"D:\Games")]
    [InlineData(@"\\?\UNC\host\share", @"\\?\UNC\host\share")]
    [InlineData(@"\\?\Volume{0}\", @"\\?\Volume{0}\")]
    [InlineData(@"\\host\share", @"\\host\share")]
    [InlineData(@"Sibling", @"C:\Games\Sibling")]
    [InlineData(@"..\Elsewhere", @"C:\Elsewhere")]
    [InlineData(@"E:\Games", @"E:\Games")]
    public void Absolute_ALinksTarget_IsALocalPathOrLeftToBeRefused(string target, string expected)
    {
        Assert.Equal(expected, GameFolderCheck.Absolute(target, @"C:\Games\StarCitizen"));
    }

    [Fact]
    public void Install_AFolderRefused_IsNullAndLoggedWithoutItsPath()
    {
        using var text = new StringWriter();
        var log = new AppLog(text, TimeProvider.System, profile: null);

        Assert.Null(Check.Install(@"\\host\share\StarCitizen\LIVE", log));
        Assert.Contains("The game's folder in the settings is not used, since it is not on a drive of this PC", text.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("host", text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Install_AFolderPassed_IsItsChannel()
    {
        Assert.Equal("LIVE", Check.Install(Live)?.Channel);
        Assert.Null(Check.Install(null));
        Assert.Null(Check.Install("  "));
    }

    [Fact]
    public void OnDisk_AChannelsFolderInTheTempFolder_IsNone()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var live = Directory.CreateDirectory(Path.Combine(folder.FullName, "StarCitizen", "LIVE")).FullName;

            Assert.Null(GameFolderCheck.OnDisk.Problem(live));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
