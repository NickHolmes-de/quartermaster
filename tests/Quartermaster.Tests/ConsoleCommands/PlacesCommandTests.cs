using Quartermaster.ConsoleCommands;
using Quartermaster.Game;
using Quartermaster.Places;
using Quartermaster.Tests.GameData.Extraction;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class PlacesCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("places-command-").FullName;
    private readonly string _appFolder;
    private readonly GameInstall _install;
    private readonly StringWriter _output = new();

    public PlacesCommandTests()
    {
        _appFolder = Directory.CreateDirectory(Path.Combine(_root, "app")).FullName;
        _install = new GameInstall(Directory.CreateDirectory(Path.Combine(_root, "StarCitizen", "LIVE")).FullName, "LIVE");
    }

    public void Dispose()
    {
        _output.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Update_AMadeUpArchive_WritesTheStoreAndPrintsOneLine()
    {
        TestGameFolder.Write(_install.Folder);

        var exit = PlacesCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(0, exit);
        Assert.Matches(@"^Wrote 4 places from LIVE, 9\.9\.1\.1 \(build 1234567\) in \d+\.\d s, with 1 type and 1 amenity the app doesn't know$", _output.ToString().Trim());
        Assert.Equal(4, PlaceStoreFile.Read(PlaceStoreFile.PathFor(_appFolder, "LIVE")).Places.Count);
    }

    [Fact]
    public void Update_AFolderWithNoArchive_Exits2AndWritesNothing()
    {
        var exit = PlacesCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(2, exit);
        Assert.False(Directory.Exists(Path.Combine(_appFolder, PlaceStoreFile.FolderName)));
    }

    [Fact]
    public void Update_AFailedExtraction_Exits1AndLeavesTheStoreAsItWas()
    {
        var path = PlaceStoreFile.PathFor(_appFolder, "LIVE");
        PlaceStoreFile.Write(path, TestPlaces.Store());
        TestGameFolder.Write(_install.Folder, withDatabase: false);

        var exit = PlacesCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(1, exit);
        Assert.Contains("the store stays as it was", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal(TestPlaces.Store().Places.Count, PlaceStoreFile.Read(path).Places.Count);
    }

    [Fact]
    public void Status_NoStore_SaysToUpdate()
    {
        var exit = PlacesCommand.Status(_appFolder, _ => _install.Folder, _output);

        Assert.Equal(0, exit);
        Assert.Contains("No store of places yet", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1234567", "it matches the game's last build")]
    [InlineData("7654321", "the game's last build is 7654321: run quartermaster places update")]
    [InlineData(null, "no Game.log names the game's build")]
    public void Status_AStore_ComparesItsBuildWithTheLogs(string? logBuild, string expected)
    {
        PlaceStoreFile.Write(PlaceStoreFile.PathFor(_appFolder, "LIVE"), TestPlaces.Store());
        if (logBuild is not null)
        {
            File.WriteAllText(Path.Combine(_install.Folder, "Game.log"), $"<2026-01-01T12:00:00.250Z> BackupNameAttachment=\" Build({logBuild}) 01 Jan 26 (13 00 00)\"  -- used by backup system\n");
        }

        var exit = PlacesCommand.Status(_appFolder, channel => channel == "LIVE" ? _install.Folder : "nowhere", _output);

        Assert.Equal(0, exit);
        Assert.StartsWith("LIVE: 9.9.1.12345 (build 1234567), built ", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains(expected, _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Status_AStoreThatCantBeRead_Exits1()
    {
        Directory.CreateDirectory(Path.Combine(_appFolder, PlaceStoreFile.FolderName));
        File.WriteAllText(PlaceStoreFile.PathFor(_appFolder, "PTU"), """{ "format": 99 }""");

        var exit = PlacesCommand.Status(_appFolder, _ => _install.Folder, _output);

        Assert.Equal(1, exit);
        Assert.StartsWith("PTU: the store can't be read", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void FindFolder_TakesTheOneGivenThenTheRunningGamesThenTheSettingThenTheDefault()
    {
        var given = Path.Combine(_root, "Given", "PTU");
        var running = Path.Combine(_root, "Running", "LIVE", "Bin64", "StarCitizen.exe");
        var setting = Path.Combine(_root, "Setting", "EPTU");
        var fallback = Path.Combine(_root, "Default", "LIVE");

        Assert.Equal("PTU", PlacesCommand.FindFolder(given, () => running, () => setting, fallback)?.Channel);
        Assert.Equal(Path.Combine(_root, "Running", "LIVE"), PlacesCommand.FindFolder(null, () => running, () => setting, fallback)?.Folder);
        Assert.Equal("EPTU", PlacesCommand.FindFolder(null, () => null, () => setting, fallback)?.Channel);
        Assert.Equal(fallback, PlacesCommand.FindFolder(null, () => null, () => null, fallback)?.Folder);
    }
}
