using Quartermaster.App;
using Quartermaster.Places;
using Quartermaster.Store.Sqlite;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.App;

/// <summary>The universe's file, written by its own write from a made-up store of places and read back (DEV-7).</summary>
public sealed class UniverseFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("universe-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Written(PlaceStore? store = null)
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        UniverseFile.Write(path, store ?? TestPlaces.Store());
        return path;
    }

    /// <summary>Changes the written file with <paramref name="statements"/>, run in order on a connection of its own.</summary>
    private string Changed(params string[] statements)
    {
        var path = Written();
        using var connection = SqliteConnection.Open(path, SqliteOpenOptions.ReadWrite);
        foreach (var statement in statements)
        {
            connection.Execute(statement);
        }

        return path;
    }

    [Fact]
    public void PathFor_AChannel_IsItsFileInTheUniverseFolder()
    {
        Assert.Equal(Path.Combine(_folder, "universe", "PTU.db"), UniverseFile.PathFor(_folder, "ptu"));
        Assert.Throws<ArgumentException>(() => UniverseFile.PathFor(_folder, @"..\x"));
    }

    [Fact]
    public void Paths_AreLivesFirstThenByChannel_AndNoneWithNoFolder()
    {
        Assert.Empty(UniverseFile.Paths(_folder));
        foreach (var channel in new[] { "PTU", "EPTU", "LIVE" })
        {
            UniverseFile.Write(UniverseFile.PathFor(_folder, channel), TestPlaces.Store());
        }

        Assert.Equal(["LIVE", "EPTU", "PTU"], UniverseFile.Paths(_folder).Select(Path.GetFileNameWithoutExtension));
    }

    [Fact]
    public void Stale_IsAnotherBuildThanTheGames_AndNeverWhileItIsNotKnown()
    {
        var header = UniverseFile.ReadHeader(Written());

        Assert.False(UniverseFile.Stale(header.Build, header.Build));
        Assert.True(UniverseFile.Stale(header.Build, header.Build + "1"));
        Assert.False(UniverseFile.Stale(header.Build, null));
    }

    [Fact]
    public void ReadHeader_IsTheStoresBuild()
    {
        var store = TestPlaces.Store() with { BuiltAt = new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.FromHours(1)).AddTicks(1234567) };

        var header = UniverseFile.ReadHeader(Written(store));

        Assert.Equal(new UniverseHeader(UniverseFile.Format, "LIVE", "sc-alpha-9.9.0", "9.9.1.12345", "1234567", store.BuiltAt), header);
        Assert.Equal(TimeSpan.Zero, header.BuiltAt.Offset);
    }

    [Fact]
    public void Read_APlace_IsThePlaceWritten()
    {
        var written = TestPlaces.Store();

        var read = UniverseFile.Read(Written(written));

        Assert.Equal(written.Places.Select(p => p.Key), read.Places.Select(p => p.Key));
        foreach (var (before, after) in written.Places.Zip(read.Places))
        {
            Assert.Equal(before.Name, after.Name);
            Assert.Equal(before.Kind, after.Kind);
            Assert.Equal(before.Parent, after.Parent);
            Assert.Equal(before.Shown, after.Shown);
            Assert.Equal(before.Position, after.Position);
            Assert.Equal(before.EntityNames, after.EntityNames);

            // Only the services the app knows are written.
            Assert.Equal(before.Services.Where(Services.All.Contains), after.Services);
        }

        Assert.False(read.Places.Single(p => p.Key == "Hidden").Shown);
        Assert.Null(read.Places.Single(p => p.Key == "Unplaced").Position);
        Assert.Equal(["Outpost_Varra_Millers"], read.Places.Single(p => p.Key == "MillersRest").EntityNames);
        Assert.Equal((written.Channel, written.Build), (read.Channel, read.Build));
    }

    [Fact]
    public void Read_ADescription_IsAsTheViewSendsIt()
    {
        var store = TestPlaces.Store();
        var places = store.Places.ToList();
        places[2] = places[2] with { Description = "A world of dust. Its year is 900 days. Storms never end." };
        places[3] = places[3] with { Description = "Built in 2950." };

        var read = UniverseFile.Read(Written(store with { Places = places }));

        Assert.Equal("A world of dust. Storms never end.", read.Places[2].Description);
        Assert.Null(read.Places[3].Description);
    }

    [Fact]
    public void Read_AParentTheStoreLacks_IsNone()
    {
        var store = TestPlaces.Store();
        var places = store.Places.ToList();
        places[4] = places[4] with { Parent = "Gone" };

        Assert.Null(UniverseFile.Read(Written(store with { Places = places })).Places[4].Parent);
    }

    [Fact]
    public void Write_OverAnOldFile_ReplacesIt_AndDeletesWhatAKilledUpdateLeft()
    {
        var path = Written();
        var left = path + ".abc123.tmp";
        File.WriteAllText(left, "half");

        Written(TestPlaces.Store() with { Build = "7654321" });

        Assert.Equal("7654321", UniverseFile.ReadHeader(path).Build);
        Assert.False(File.Exists(left));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    public static TheoryData<string[]> Refusals => new()
    {
        { ["UPDATE header SET format = 99"] },
        { ["UPDATE header SET format = 'one'"] },
        { ["DROP TABLE header"] },
        { ["DELETE FROM header"] },
        { ["INSERT INTO header SELECT * FROM header"] },
        { ["INSERT INTO place_positions SELECT * FROM place_positions"] },
        { ["DROP TABLE header", "CREATE VIEW header AS SELECT 1 AS format, 'LIVE' AS channel"] },
        { ["ALTER TABLE place_entities DROP COLUMN entity_name"] },
        { ["DROP TABLE place_positions"] },
        { ["DROP TABLE places", "CREATE VIEW places AS SELECT 1 AS number"] },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Read_AFileItRefuses_ThrowsInvalidData(string[] change) =>
        Assert.Throws<InvalidDataException>(() => UniverseFile.Read(Changed(change)));

    [Fact]
    public void Read_AnotherFormat_SaysBothFormats()
    {
        var refused = Assert.Throws<InvalidDataException>(() => UniverseFile.ReadHeader(Changed("UPDATE header SET format = 99")));

        Assert.Equal($"A universe's file of format 99; the app reads format {UniverseFile.Format}", refused.Message);
    }

    [Fact]
    public void Read_AFileThatIsNotSqlite_NamesSqlitesCodeAlone()
    {
        var path = UniverseFile.PathFor(_folder, "LIVE");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [.. Enumerable.Range(0, 8192).Select(i => (byte)(i * 7))]);

        var refused = Assert.Throws<InvalidDataException>(() => UniverseFile.ReadHeader(path));

        Assert.Matches(@"^A universe's file SQLite can't read \(error \d+\)$", refused.Message);
    }

    [Fact]
    public void ReadHeader_ReadsNoOtherTable()
    {
        // The header alone is read, so a file whose places' tables are gone still gives it.
        var path = Changed("DROP TABLE places");

        Assert.Equal("1234567", UniverseFile.ReadHeader(path).Build);
        Assert.Throws<InvalidDataException>(() => UniverseFile.Read(path));
    }
}
