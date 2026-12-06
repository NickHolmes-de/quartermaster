using Quartermaster.Game;
using Quartermaster.GameData.Extraction;
using Quartermaster.Places;

namespace Quartermaster.Tests.GameData.Extraction;

public sealed class PlacesExtractionTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly string _root = Directory.CreateTempSubdirectory("places-extraction-").FullName;
    private readonly GameInstall _install;

    public PlacesExtractionTests()
    {
        _install = new GameInstall(Directory.CreateDirectory(Path.Combine(_root, "StarCitizen", "LIVE")).FullName, "LIVE");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private PlacesResult Run() => GameDataExtraction.Run(_install, Now).Places;

    [Fact]
    public void Run_AMadeUpArchive_KeepsThePlacesWhoseParentsLeadToAStarAndThatHaveAName()
    {
        TestGameFolder.Write(_install.Folder);

        var result = Run();

        Assert.Equal(["StarMapObject.Ostrin", "StarMapObject.Kesh", "StarMapObject.Rest", "StarMapObject.Odd"], result.Store.Places.Select(place => place.Key));
    }

    [Fact]
    public void Run_AMadeUpArchive_StampsTheStoreWithTheBuild()
    {
        TestGameFolder.Write(_install.Folder);

        var store = Run().Store;

        Assert.Equal(("LIVE", "sc-alpha-9.9.0", "9.9.1.1", "1234567", Now), (store.Channel, store.Branch, store.Version, store.Build, store.BuiltAt));
    }

    [Fact]
    public void Run_APlace_GetsItsNameKindParentServicesPositionAndEntityNames()
    {
        TestGameFolder.Write(_install.Folder);

        var outpost = Run().Store.Places.Single(place => place.Key == "StarMapObject.Rest");

        Assert.Equal("Miller's Rest", outpost.Name);
        Assert.Equal(PlaceKind.Outpost, outpost.Kind);
        Assert.Equal("StarMapObject.Kesh", outpost.Parent);
        Assert.True(outpost.Shown);
        Assert.Equal([Services.VehicleServices, Services.BuyShip, Services.RentShip, "Sell Hats"], outpost.Services);
        Assert.Equal(["Outpost_Rest"], outpost.EntityNames);

        // The planet's container is turned 90 degrees about z, so the outpost's 10 m along x lie along y.
        var position = outpost.Position!.Value;
        Assert.Equal(1000, position.X, 6);
        Assert.Equal(10, position.Y, 6);
        Assert.Equal(0, position.Z, 6);
    }

    [Fact]
    public void Run_ADescription_IsKeptCleanedOnlyWhenItIsThePlacesOwn()
    {
        TestGameFolder.Write(_install.Folder);

        var places = Run().Store.Places;

        Assert.Equal("A wet world. Known for rain and storms, 40 days a year.", places.Single(place => place.Key == "StarMapObject.Kesh").Description);
        Assert.All(places.Where(place => place.Key != "StarMapObject.Kesh"), place => Assert.Null(place.Description));
    }

    [Fact]
    public void Run_ARecordNamedTwice_KeepsTheFirstPositionAndEveryEntityName()
    {
        TestGameFolder.Write(_install.Folder);

        var planet = Run().Store.Places.Single(place => place.Key == "StarMapObject.Kesh");

        Assert.Equal(new Position(1000, 0, 0), planet.Position);
        Assert.Equal(["Kesh_Planet", "kesh_planet_alias"], planet.EntityNames);
    }

    [Fact]
    public void Run_OneLevelOfExternalContainers_LeavesDeeperOnesUnopened()
    {
        TestGameFolder.Write(_install.Folder);

        var result = Run();

        Assert.Equal(2, result.ContainersOpened);
        var hidden = result.Store.Places.Single(place => place.Key == "StarMapObject.Odd");
        Assert.Null(hidden.Position);
        Assert.False(hidden.Shown);
    }

    [Fact]
    public void Run_AMiningProviderAContainersPivotNames_IsTiedToItsChildsPlace_AndOneTooDeepIsCounted()
    {
        TestGameFolder.Write(_install.Folder);

        var mining = GameDataExtraction.Run(_install, Now).Mining;

        Assert.Equal(new ExtractedProviderPlace("HPP_Kesh", "StarMapObject.Kesh"), Assert.Single(mining.ProviderPlaces));
        Assert.Equal(1, mining.UnplacedProviders);
    }

    [Fact]
    public void Run_APivotThatIsNoXml_TiesNoProvider_AndKeepsThePlaces()
    {
        TestGameFolder.Write(_install.Folder, brokenPivot: true);

        var result = GameDataExtraction.Run(_install, Now);

        Assert.Equal((0, 2), (result.Mining.ProviderPlaces.Count, result.Mining.UnplacedProviders));
        Assert.Equal(4, result.Places.Store.Places.Count);
    }

    [Fact]
    public void Run_ATypeOrAmenityTheTablesLack_IsCounted()
    {
        TestGameFolder.Write(_install.Folder);

        var result = Run();

        Assert.Equal(["Weird"], result.UnknownKinds);
        Assert.Equal(["Sell Hats"], result.UnknownServices);
        Assert.Equal(PlaceKind.Place, result.Store.Places.Single(place => place.Key == "StarMapObject.Odd").Kind);
    }

    [Fact]
    public void Run_AnArchiveWithNoDatabase_Throws()
    {
        TestGameFolder.Write(_install.Folder, withDatabase: false);

        var error = Assert.Throws<InvalidDataException>(() => Run());

        Assert.Contains("Game2.dcb", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_AFolderWithNoManifest_Throws()
    {
        TestGameFolder.Write(_install.Folder, withManifest: false);

        Assert.Throws<FileNotFoundException>(() => Run());
    }

    [Fact]
    public void ReadManifest_AManifestWithoutTheBuild_IsRefused()
    {
        File.WriteAllText(Path.Combine(_install.Folder, BuildManifest.FileName), """{ "Data": { "Branch": "b", "Version": "v" } }""");

        Assert.Throws<InvalidDataException>(() => BuildManifest.Read(_install.Folder));
    }
}
