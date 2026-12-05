using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.App;

public sealed class PlacesStatusTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("places-status-").FullName;
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly PlacesStatus _status;

    public PlacesStatusTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _status = new PlacesStatus(_folder, _log);
    }

    public void Dispose()
    {
        _log.Dispose();
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Watch_AStoreWritten_CallsChanged()
    {
        // A write raises more than one event, and one may come after the watcher is gone, so nothing it calls is disposed.
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = _status.Watch(() => changed.TrySetResult());
        Assert.NotNull(watcher);

        await File.WriteAllTextAsync(Path.Combine(_folder, PlaceStoreFile.FolderName, "LIVE.json"), "{}", TestContext.Current.CancellationToken);

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Note_NothingLoaded_IsNone()
    {
        Assert.Null(_status.Note);
        Assert.False(_status.NeedsUpdate);
    }

    [Fact]
    public void Load_NoStore_NotesItIsNotBuiltAndLogsIt()
    {
        Assert.True(_status.Load("LIVE"));

        Assert.Equal(PlacesStatus.NotBuiltNote, _status.Note);
        Assert.True(_status.NeedsUpdate);
        Assert.Null(_status.Index);
        Assert.Contains("There is no store of places for LIVE", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_AStore_GivesItsQueriesAndNoNoteUntilTheBuildIsKnown()
    {
        WriteStore("LIVE", "1234567");

        _status.Load("LIVE");

        Assert.Null(_status.Note);
        Assert.NotNull(_status.Index?.Get("MillersRest"));
    }

    [Fact]
    public void GameBuild_TheStoresBuild_LeavesNoNote()
    {
        WriteStore("LIVE", "1234567");
        _status.Load("LIVE");

        Assert.False(_status.GameBuild("LIVE", "1234567"));

        Assert.Null(_status.Note);
    }

    [Fact]
    public void GameBuild_AnotherBuild_NotesThePatchAndLogsBothBuildsWithoutAPlace()
    {
        WriteStore("LIVE", "1234567");
        _status.Load("LIVE");

        Assert.True(_status.GameBuild("LIVE", "7654321"));

        Assert.Equal(PlacesStatus.PatchNote, _status.Note);
        Assert.NotNull(_status.Index);
        var log = _logText.ToString();
        Assert.Contains("The store of places for LIVE is from build 1234567, and the game is build 7654321", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Miller", log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1234567", "7654321", true)]
    [InlineData("1234567", "1234567", false)]
    [InlineData(null, "7654321", false)]
    [InlineData("1234567", null, false)]
    public void ChartsDated_OnlyAStoreOfAnotherBuildThanTheGames_IsDated(string? storeBuild, string? gameBuild, bool dated)
    {
        if (storeBuild is not null)
        {
            WriteStore("LIVE", storeBuild);
        }

        _status.Load("LIVE");
        if (gameBuild is not null)
        {
            _status.GameBuild("LIVE", gameBuild);
        }

        Assert.Equal(dated, _status.ChartsDated);
        Assert.Equal(dated, _status.Note == PlacesStatus.PatchNote);
    }

    [Fact]
    public void GameBuild_TheSameMismatchAgain_LogsItOnce()
    {
        WriteStore("LIVE", "1234567");
        _status.Load("LIVE");

        _status.GameBuild("LIVE", "7654321");
        _status.GameBuild("LIVE", "7654321");

        Assert.Single(_logText.ToString().Split('\n'), line => line.Contains("is from build", StringComparison.Ordinal));
    }

    [Fact]
    public void Refresh_AfterTheStoreIsUpdated_TakesTheNoteAway()
    {
        WriteStore("LIVE", "1234567");
        _status.Load("LIVE");
        _status.GameBuild("LIVE", "7654321");

        WriteStore("LIVE", "7654321", DateTime.UtcNow.AddMinutes(1));

        Assert.True(_status.Refresh());
        Assert.Null(_status.Note);
        Assert.Equal("7654321", _status.Index?.Store.Build);
    }

    [Fact]
    public void Refresh_AStoreUnchanged_ReadsNothing()
    {
        _status.Load("LIVE");

        Assert.False(_status.Refresh());
        Assert.Equal(PlacesStatus.NotBuiltNote, _status.Note);
    }

    [Fact]
    public void Load_AStoreOfAnOlderFormat_IsRefused_AndTheTraySaysAnUpdateIsNeeded()
    {
        Directory.CreateDirectory(Path.Combine(_folder, PlaceStoreFile.FolderName));
        File.WriteAllText(PlaceStoreFile.PathFor(_folder, "LIVE"), """{ "format": 1 }""");

        _status.Load("LIVE");

        Assert.Null(_status.Index);
        Assert.Equal(PlacesStatus.UpdateNeededNote, _status.Note);
        Assert.True(_status.NeedsUpdate);
        Assert.Contains("The store of places for LIVE is refused: A store of places of format 1; the app reads format 2", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_AStoreAPassingLockKeptFromBeingRead_ReadsItAgain()
    {
        WriteStore("LIVE", "1234567");
        var path = PlaceStoreFile.PathFor(_folder, "LIVE");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _status.Load("LIVE");
        }

        Assert.Null(_status.Index);
        Assert.Contains("The store of places for LIVE can't be read: IOException", _logText.ToString(), StringComparison.Ordinal);

        // The file's time is unchanged, but the read failed, so the next refresh reads it.
        Assert.True(_status.Refresh());
        Assert.Equal("1234567", _status.Index?.Store.Build);
        Assert.Null(_status.Note);
    }

    [Theory]
    [InlineData(false, "places")]
    [InlineData(true, "entity_names")]
    [InlineData(true, "key")]
    public void Load_AStoreWithANullPart_IsRefusedNotThrown(bool inAPlace, string part)
    {
        WriteStore("LIVE", "1234567");
        var path = PlaceStoreFile.PathFor(_folder, "LIVE");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
        var owner = inAPlace ? json["places"]![0]! : json;
        Assert.NotNull(owner[part]);
        owner[part] = null;
        File.WriteAllText(path, json.ToJsonString());

        _status.Load("LIVE");

        Assert.Null(_status.Index);
        Assert.Equal(PlacesStatus.UpdateNeededNote, _status.Note);
        Assert.Contains("The store of places for LIVE is refused: A store of places that can't be read", _logText.ToString(), StringComparison.Ordinal);

        // A refused store is read again only once it changes.
        Assert.False(_status.Refresh());
    }

    [Fact]
    public void GameBuild_AnotherChannel_LoadsThatChannelsStore()
    {
        WriteStore("LIVE", "1234567");
        WriteStore("PTU", "2222222");
        _status.Load("LIVE");

        _status.GameBuild("PTU", "2222222");

        Assert.Equal("PTU", _status.Channel);
        Assert.Equal("2222222", _status.Index?.Store.Build);
        Assert.Null(_status.Note);
    }

    private void WriteStore(string channel, string build, DateTime? written = null)
    {
        var path = PlaceStoreFile.PathFor(_folder, channel);
        PlaceStoreFile.Write(path, TestPlaces.Store() with { Channel = channel, Build = build });
        if (written is { } time)
        {
            File.SetLastWriteTimeUtc(path, time);
        }
    }
}
