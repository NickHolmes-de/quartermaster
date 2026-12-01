using Quartermaster.Places;

namespace Quartermaster.Tests.Places;

public sealed class PlaceStoreFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("places-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void PathFor_AChannel_IsItsFileInThePlacesFolder()
    {
        Assert.Equal(Path.Combine(_folder, "places", "PTU.json"), PlaceStoreFile.PathFor(_folder, "ptu"));
        Assert.Throws<ArgumentException>(() => PlaceStoreFile.PathFor(_folder, @"..\x"));
    }

    [Fact]
    public void Paths_AreLivesFirstThenByChannel_AndNoneWithNoFolder()
    {
        Assert.Empty(PlaceStoreFile.Paths(_folder));
        foreach (var channel in new[] { "PTU", "EPTU", "LIVE" })
        {
            PlaceStoreFile.Write(PlaceStoreFile.PathFor(_folder, channel), TestPlaces.Store());
        }

        Assert.Equal(["LIVE", "EPTU", "PTU"], PlaceStoreFile.Paths(_folder).Select(Path.GetFileNameWithoutExtension));
    }

    [Fact]
    public void Stale_IsAnotherBuildThanTheGames_AndNeverWhileItIsNotKnown()
    {
        var store = TestPlaces.Store();

        Assert.False(PlaceStoreFile.Stale(store, store.Build));
        Assert.True(PlaceStoreFile.Stale(store, store.Build + "1"));
        Assert.False(PlaceStoreFile.Stale(store, null));
    }

    [Fact]
    public void Write_ThenRead_GivesTheSameStore()
    {
        var path = PlaceStoreFile.PathFor(_folder, "LIVE");
        var store = TestPlaces.Store();

        PlaceStoreFile.Write(path, store);
        var read = PlaceStoreFile.Read(path);

        Assert.Equal(store with { Places = [] }, read with { Places = [] });
        Assert.Equal(store.Places.Count, read.Places.Count);
        var outpost = read.Places.Single(place => place.Key == "MillersRest");
        Assert.Equal("Miller’s Rest", outpost.Name);
        Assert.Equal(PlaceKind.Outpost, outpost.Kind);
        Assert.Equal(new Position(1e10 + 2e8, 1e5, 0), outpost.Position);
        Assert.Equal([Services.LandingPad, "Buy Hats"], outpost.Services);
        Assert.Equal(["Outpost_Varra_Millers"], outpost.EntityNames);
        Assert.Null(read.Places.Single(place => place.Key == "Unplaced").Position);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void Write_OverAStore_ReplacesIt()
    {
        var path = PlaceStoreFile.PathFor(_folder, "LIVE");
        PlaceStoreFile.Write(path, TestPlaces.Store());

        PlaceStoreFile.Write(path, TestPlaces.Store() with { Build = "7654321", Places = [] });

        Assert.Equal("7654321", PlaceStoreFile.Read(path).Build);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public void Read_AStoreOfAnotherFormat_IsRefusedNamingIt()
    {
        var path = Path.Combine(_folder, "LIVE.json");
        File.WriteAllText(path, """{ "format": 3, "something_else": [] }""");

        var error = Assert.Throws<InvalidDataException>(() => PlaceStoreFile.Read(path));

        Assert.Contains("format 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AStoreOfFormatOne_IsRefused_SinceItHasNoDescriptions()
    {
        var path = Path.Combine(_folder, "LIVE.json");
        var store = Tests.Places.TestPlaces.Store();
        PlaceStoreFile.Write(path, store);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"format\":2", "\"format\":1", StringComparison.Ordinal));

        var error = Assert.Throws<InvalidDataException>(() => PlaceStoreFile.Read(path));

        Assert.Contains("format 1; the app reads format 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteAndRead_KeepAPlacesDescription()
    {
        var path = Path.Combine(_folder, "LIVE.json");
        var store = Tests.Places.TestPlaces.Store();
        PlaceStoreFile.Write(path, store with { Places = [store.Places[0] with { Description = "A made-up world." }] });

        Assert.Equal("A made-up world.", PlaceStoreFile.Read(path).Places[0].Description);
    }

    [Fact]
    public void Read_AFileThatIsNoStore_IsRefused()
    {
        var path = Path.Combine(_folder, "LIVE.json");
        File.WriteAllText(path, "not json");

        Assert.Throws<InvalidDataException>(() => PlaceStoreFile.Read(path));
    }

    [Fact]
    public void Read_NoStore_ThrowsFileNotFound()
    {
        Assert.Throws<FileNotFoundException>(() => PlaceStoreFile.Read(Path.Combine(_folder, "LIVE.json")));
    }
}
