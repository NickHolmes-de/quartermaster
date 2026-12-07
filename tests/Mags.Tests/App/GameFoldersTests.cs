using Mags.App;
using Mags.Game;

namespace Mags.Tests.App;

public sealed class GameFoldersTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "qm-folders");
    private static readonly string Given = Path.Combine(Root, "Given", "PTU");
    private static readonly GameInstall Running = new(Path.Combine(Root, "Running", "LIVE"), "LIVE");
    private static readonly string Setting = Path.Combine(Root, "Setting", "EPTU");
    private static readonly GameInstall? SettingInstall = GameInstall.FromSetting(Setting);
    private static readonly string Fallback = Path.Combine(Root, "Default", "LIVE");

    [Fact]
    public void Find_TakesTheOneGivenThenTheRunningGamesThenTheSettingThenTheDefault()
    {
        Assert.Equal("PTU", GameFolders.Find(Given, () => Running, () => SettingInstall, Fallback)?.Channel);
        Assert.Equal(Running, GameFolders.Find(null, () => Running, () => SettingInstall, Fallback));
        Assert.Equal("EPTU", GameFolders.Find(null, () => null, () => SettingInstall, Fallback)?.Channel);
        Assert.Equal(Fallback, GameFolders.Find(null, () => null, () => null, Fallback)?.Folder);
        Assert.Null(GameFolders.Find(null, () => null, () => null, defaultFolder: null));
    }

    [Fact]
    public void Find_AFolderGiven_AsksNeitherTheGameNorTheSetting() =>
        Assert.Equal("PTU", GameFolders.Find(Given, () => throw new InvalidOperationException("asked"), () => throw new InvalidOperationException("asked"), Fallback)?.Channel);

    [Fact]
    public void WhileRunning_TheGameAbsent_IsNullAndNeverTheSettingOrTheDefault() =>
        Assert.Null(GameFolders.WhileRunning(isRunning: false, running: null, () => SettingInstall));

    /// <summary>
    /// When Windows refuses the process's path, the game runs with no folder of its own, and the setting's folder is
    /// used, so that <c>voice check</c> reads the player's bindings and doesn't say the game is not running (#230).
    /// </summary>
    [Fact]
    public void WhileRunning_ThePathRefused_IsTheSettingsFolder()
    {
        var game = new RunningGame(ExecutablePath: null, StartTime: null);

        Assert.Equal("EPTU", GameFolders.WhileRunning(isRunning: true, GameFolders.Of(game), () => SettingInstall)?.Channel);
        Assert.Equal(Running, GameFolders.WhileRunning(isRunning: true, Running, () => SettingInstall));
    }

    [Fact]
    public void Of_TheProcessesPath_IsItsChannelsFolder()
    {
        Assert.Equal(Running, GameFolders.Of(new RunningGame(Path.Combine(Running.Folder, "Bin64", GameInstall.ExecutableName), null)));
        Assert.Null(GameFolders.Of(new RunningGame(null, null)));
        Assert.Null(GameFolders.Of(null));
    }
}
