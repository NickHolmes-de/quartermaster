using Quartermaster.App;
using Quartermaster.Logging;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Tests.Places;
using Quartermaster.Voice.Llm;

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
    public async Task Watch_AFileWritten_CallsChanged()
    {
        // A write raises more than one event, and one may come after the watcher is gone, so nothing it calls is disposed.
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = _status.Watch(() => changed.TrySetResult());
        Assert.NotNull(watcher);

        await File.WriteAllTextAsync(Path.Combine(_folder, UniverseFile.FolderName, "LIVE.db"), "x", TestContext.Current.CancellationToken);

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Note_NothingLoaded_IsNone()
    {
        Assert.Null(_status.Note);
        Assert.False(_status.NeedsUpdate);
    }

    [Fact]
    public void Load_NoFile_NotesItIsNotBuiltAndLogsIt()
    {
        Assert.True(_status.Load("LIVE"));

        Assert.Equal(PlacesStatus.NotBuiltNote, _status.Note);
        Assert.Equal("Game data: not built yet", _status.Note);
        Assert.True(_status.NeedsUpdate);
        Assert.Null(_status.Index);
        Assert.Contains("There is no game data for LIVE", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_AFile_GivesItsQueriesAndNoNoteUntilTheBuildIsKnown()
    {
        WriteFile("LIVE", "1234567");

        _status.Load("LIVE");

        Assert.Null(_status.Note);
        Assert.NotNull(_status.Index?.Get("MillersRest"));
    }

    [Fact]
    public void Load_AFile_LogsItsSizeAndTimeWithoutAPlace()
    {
        WriteFile("LIVE", "1234567");

        _status.Load("LIVE");

        var log = _logText.ToString();
        Assert.Matches(@"Loaded the game's data for LIVE: \d+ KB in \d+ ms", log);
        Assert.DoesNotContain("Miller", log, StringComparison.Ordinal);
    }

    [Fact]
    public void GameBuild_TheFilesBuild_LeavesNoNote()
    {
        WriteFile("LIVE", "1234567");
        _status.Load("LIVE");

        Assert.False(_status.GameBuild("LIVE", "1234567"));

        Assert.Null(_status.Note);
    }

    [Fact]
    public void GameBuild_AnotherBuild_NotesThePatchAndLogsBothBuildsWithoutAPlace()
    {
        WriteFile("LIVE", "1234567");
        _status.Load("LIVE");

        Assert.True(_status.GameBuild("LIVE", "7654321"));

        Assert.Equal(PlacesStatus.PatchNote, _status.Note);
        Assert.NotNull(_status.Index);
        var log = _logText.ToString();
        Assert.Contains("The game's data for LIVE is from build 1234567, and the game is build 7654321", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Miller", log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1234567", "7654321", true)]
    [InlineData("1234567", "1234567", false)]
    [InlineData(null, "7654321", false)]
    [InlineData("1234567", null, false)]
    public void ChartsDated_OnlyAFileOfAnotherBuildThanTheGames_IsDated(string? fileBuild, string? gameBuild, bool dated)
    {
        if (fileBuild is not null)
        {
            WriteFile("LIVE", fileBuild);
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
        WriteFile("LIVE", "1234567");
        _status.Load("LIVE");

        _status.GameBuild("LIVE", "7654321");
        _status.GameBuild("LIVE", "7654321");

        Assert.Single(_logText.ToString().Split('\n'), line => line.Contains("is from build", StringComparison.Ordinal));
    }

    [Fact]
    public void Refresh_AfterTheFileIsUpdated_TakesTheNoteAway()
    {
        WriteFile("LIVE", "1234567");
        _status.Load("LIVE");
        _status.GameBuild("LIVE", "7654321");

        WriteFile("LIVE", "7654321", DateTime.UtcNow.AddMinutes(1));

        Assert.True(_status.Refresh());
        Assert.Null(_status.Note);
        Assert.Equal("7654321", _status.Index?.Store.Build);
    }

    [Fact]
    public void Refresh_AFileUnchanged_ReadsNothing()
    {
        _status.Load("LIVE");

        Assert.False(_status.Refresh());
        Assert.Equal(PlacesStatus.NotBuiltNote, _status.Note);
    }

    [Fact]
    public void Load_AFileOfAnotherFormat_IsRefused_AndTheTraySaysAnUpdateIsNeeded()
    {
        var path = WriteFile("LIVE", "1234567");
        using (var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite))
        {
            connection.Execute("UPDATE header SET format = 99");
        }

        _status.Load("LIVE");

        Assert.Null(_status.Index);
        Assert.Equal(PlacesStatus.UpdateNeededNote, _status.Note);
        Assert.True(_status.NeedsUpdate);
        Assert.Contains($"The game's data for LIVE is refused: A universe's file of format 99; the app reads format {UniverseFile.Format}", _logText.ToString(), StringComparison.Ordinal);

        // A refused file is read again only once it changes.
        Assert.False(_status.Refresh());
    }

    [Fact]
    public void Refresh_AFileAPassingLockKeptFromBeingRead_ReadsItAgain()
    {
        var path = WriteFile("LIVE", "1234567");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _status.Load("LIVE");
        }

        Assert.Null(_status.Index);
        Assert.Contains("The game's data for LIVE can't be read: IOException", _logText.ToString(), StringComparison.Ordinal);

        // The file's time is unchanged, but the read failed, so the next refresh reads it.
        Assert.True(_status.Refresh());
        Assert.Equal("1234567", _status.Index?.Store.Build);
        Assert.Null(_status.Note);
    }

    [Fact]
    public void GameBuild_AnotherChannel_LoadsThatChannelsFile()
    {
        WriteFile("LIVE", "1234567");
        WriteFile("PTU", "2222222");
        _status.Load("LIVE");

        _status.GameBuild("PTU", "2222222");

        Assert.Equal("PTU", _status.Channel);
        Assert.Equal("2222222", _status.Index?.Store.Build);
        Assert.Null(_status.Note);
    }

    [Fact]
    public void Load_WithTheCrewStore_WritesThePlacesTablesAsTheAdapterWouldFromTheStore()
    {
        using var crew = CrewStore.Open();
        var status = new PlacesStatus(_folder, _log, () => crew);
        WriteFile("LIVE", "1234567");

        status.Load("LIVE");

        // The rows PlacesAdapter gives for the same store, row for row.
        var expected = PlacesAdapter.Rows(new PlaceIndex(TestPlaces.Store() with { Build = "1234567" }));
        foreach (var table in expected.Tables)
        {
            Assert.Equal(expected.Of(table), Rows(crew, table));
        }

        Assert.NotEmpty(Rows(crew, StoreTables.Places));
    }

    [Fact]
    public void Refresh_WithTheCrewStore_AFileReplacedWhileTheAppRuns_IsLoadedAgain()
    {
        using var crew = CrewStore.Open();
        var status = new PlacesStatus(_folder, _log, () => crew);
        WriteFile("LIVE", "1234567");
        status.Load("LIVE");

        var store = TestPlaces.Store();
        WriteFile("LIVE", "7654321", DateTime.UtcNow.AddMinutes(1), store with { Places = store.Places.Take(3).ToList() });

        status.Refresh();

        Assert.Equal("7654321", status.Index?.Store.Build);
        Assert.Equal(3, Rows(crew, StoreTables.Places).Count);
    }

    [Fact]
    public void Load_WithTheCrewStore_ARefusedFile_EmptiesThePlaces()
    {
        using var crew = CrewStore.Open();
        var status = new PlacesStatus(_folder, _log, () => crew);
        var path = WriteFile("LIVE", "1234567");
        status.Load("LIVE");
        Assert.NotEmpty(Rows(crew, StoreTables.Places));

        using (var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite))
        {
            connection.Execute("UPDATE header SET format = 99");
        }

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        status.Refresh();

        Assert.Null(status.Index);
        Assert.Empty(Rows(crew, StoreTables.Places));
        Assert.Empty(Rows(crew, StoreTables.PlaceEntities));
    }

    /// <summary>Every row of <paramref name="table"/> in the crew member's store, in its columns' order, by its first column.</summary>
    private static List<object?[]> Rows(CrewStore crew, StoreTable table)
    {
        using var reader = SqliteConnection.Open(crew.Databases.Single(d => d.Schema == table.Schema).Uri, SqliteOpenOptions.ReadOnly | SqliteOpenOptions.Uri);
        using var read = reader.Prepare($"SELECT * FROM {table.Name} ORDER BY rowid");
        var rows = new List<object?[]>();
        while (read.Step())
        {
            var row = new object?[table.Columns.Count];
            for (var i = 0; i < row.Length; i++)
            {
                row[i] = read.Kind(i) switch
                {
                    SqliteValueKind.WholeNumber => read.GetInt64(i),
                    SqliteValueKind.Real => read.GetDouble(i),
                    SqliteValueKind.Text => read.GetText(i),
                    _ => null,
                };
            }

            rows.Add(row);
        }

        return rows;
    }

    private string WriteFile(string channel, string build, DateTime? written = null, PlaceStore? store = null)
    {
        var path = UniverseFile.PathFor(_folder, channel);
        UniverseFile.Write(path, (store ?? TestPlaces.Store()) with { Channel = channel, Build = build });
        if (written is { } time)
        {
            File.SetLastWriteTimeUtc(path, time);
        }

        return path;
    }
}
