using Quartermaster.App;
using Quartermaster.ConsoleCommands;
using Quartermaster.Game;
using Quartermaster.Tests.GameData.Extraction;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.ConsoleCommands;

public sealed class GameDataCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("game-data-command-").FullName;
    private readonly string _appFolder;
    private readonly GameInstall _install;
    private readonly StringWriter _output = new();

    public GameDataCommandTests()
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
    public void Update_AMadeUpArchive_WritesTheFileAndPrintsOneLine()
    {
        TestGameFolder.Write(_install.Folder);

        var exit = GameDataCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(0, exit);
        Assert.Matches(@"^Wrote 4 places, 2 ships, 1 items, 1 blueprints, 2 contracts and 1 rocks from LIVE, 9\.9\.1\.1 \(build 1234567\) in \d+\.\d s, with 1 type and 1 amenity the app doesn't know; 1 ship name whose records disagree, 1 loadout entry naming no record, 1 item record the app can't read, 1 blueprint reference naming no record, 2 contract references naming no record, 1 mining provider tied to no place$", _output.ToString().Trim());
        Assert.Equal(4, UniverseFile.Read(UniverseFile.PathFor(_appFolder, "LIVE")).Places.Count);
        Assert.False(Directory.Exists(Path.Combine(_appFolder, "places")));
    }

    [Fact]
    public void Update_TheChannelsOldStore_IsDeleted_AndItsFolderOnceEmpty()
    {
        TestGameFolder.Write(_install.Folder);
        var places = Directory.CreateDirectory(Path.Combine(_appFolder, "places")).FullName;
        File.WriteAllText(Path.Combine(places, "LIVE.json"), "{}");
        File.WriteAllText(Path.Combine(places, "PTU.json"), "{}");

        GameDataCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal([Path.Combine(places, "PTU.json")], Directory.GetFiles(places));
        GameDataCommand.DeleteOldStore(_appFolder, "ptu");
        Assert.False(Directory.Exists(places));
    }

    [Fact]
    public void Update_AFolderWithNoArchive_Exits2AndWritesNothing()
    {
        var exit = GameDataCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(2, exit);
        Assert.False(Directory.Exists(Path.Combine(_appFolder, UniverseFile.FolderName)));
    }

    [Fact]
    public void Update_AFailedExtraction_Exits1AndLeavesTheFileAsItWas()
    {
        var path = UniverseFile.PathFor(_appFolder, "LIVE");
        UniverseFile.Write(path, TestPlaces.Store());
        TestGameFolder.Write(_install.Folder, withDatabase: false);

        var exit = GameDataCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(1, exit);
        Assert.Contains("the file stays as it was", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal(TestPlaces.Store().Places.Count, UniverseFile.Read(path).Places.Count);
    }

    [Fact]
    public void Status_NoFile_SaysToUpdate()
    {
        var exit = GameDataCommand.Status(_appFolder, _ => _install.Folder, _output);

        Assert.Equal(0, exit);
        Assert.Contains("No game data yet: run quartermaster game-data update", _output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1234567", "it matches the game's last build")]
    [InlineData("7654321", "the game's last build is 7654321: run quartermaster game-data update")]
    [InlineData(null, "no Game.log names the game's build")]
    public void Status_AFile_ComparesItsBuildWithTheLogs(string? logBuild, string expected)
    {
        UniverseFile.Write(UniverseFile.PathFor(_appFolder, "LIVE"), TestPlaces.Store());
        if (logBuild is not null)
        {
            File.WriteAllText(Path.Combine(_install.Folder, "Game.log"), $"<2026-01-01T12:00:00.250Z> BackupNameAttachment=\" Build({logBuild}) 01 Jan 26 (13 00 00)\"  -- used by backup system\n");
        }

        var exit = GameDataCommand.Status(_appFolder, channel => channel == "LIVE" ? _install.Folder : "nowhere", _output);

        Assert.Equal(0, exit);
        Assert.StartsWith("LIVE: 9.9.1.12345 (build 1234567), built ", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains(expected, _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Status_AFilesFieldsFromTheGame_AreCleaned()
    {
        // A file any program could have written, with control characters in its build's fields.
        UniverseFile.Write(
            UniverseFile.PathFor(_appFolder, "LIVE"),
            TestPlaces.Store() with { Channel = "LIVE", Version = "9.9\u001b[2J", Build = "123\u0007" });

        GameDataCommand.Status(_appFolder, _ => "nowhere", _output);

        Assert.StartsWith("LIVE: 9.9?[2J (build 123?), built ", _output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', _output.ToString());
    }

    [Fact]
    public void Update_AnErrorsMessage_IsCleaned()
    {
        // An archive that is not one: the error's message is printed, cleaned, in the one line.
        File.WriteAllBytes(Path.Combine(_install.Folder, "Data.p4k"), new byte[1000]);

        var exit = GameDataCommand.Update(_install, _appFolder, new ManualTime(DateTimeOffset.UnixEpoch), _output);

        Assert.Equal(1, exit);
        Assert.StartsWith("The game's data was not updated, and the file stays as it was: ", _output.ToString(), StringComparison.Ordinal);
        Assert.Single(_output.ToString().Trim().Split('\n'));
    }

    [Fact]
    public void Status_AFileThatCantBeRead_Exits1()
    {
        Directory.CreateDirectory(Path.Combine(_appFolder, UniverseFile.FolderName));
        File.WriteAllText(UniverseFile.PathFor(_appFolder, "PTU"), "not a database");

        var exit = GameDataCommand.Status(_appFolder, _ => _install.Folder, _output);

        Assert.Equal(1, exit);
        Assert.StartsWith("PTU: the game's data can't be read", _output.ToString(), StringComparison.Ordinal);
    }
}
