using Quartermaster.App;
using Quartermaster.Places;
using Quartermaster.Tests.Places;

namespace Quartermaster.Tests.App;

public sealed class StopNamesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-stops-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Of_AnEntityNameTheStoreKnows_IsThePlacesName_AndAnyOtherIsKept()
    {
        IReadOnlyList<PlaceIndex> stores = [TestPlaces.Index()];

        Assert.Equal("Kesh Gateway", StopNames.Of("ooc_kesh_gateway", stores));
        Assert.Equal("MISSION_QT_Beacon_42", StopNames.Of("MISSION_QT_Beacon_42", stores));
        Assert.Equal("OOC_Kesh_Gateway", StopNames.Of("OOC_Kesh_Gateway", []));
    }

    [Fact]
    public void KeyOf_AnEntityNameTheStoreKnows_IsThePlacesKey_AndAnyOtherIsKept()
    {
        IReadOnlyList<PlaceIndex> stores = [TestPlaces.Index()];

        Assert.Equal("KeshGateway", StopNames.KeyOf("ooc_kesh_gateway", stores));
        Assert.Equal("MISSION_QT_Beacon_42", StopNames.KeyOf("MISSION_QT_Beacon_42", stores));

        PlaceIndex? index = null;
        var key = StopNames.KeysThrough(() => index);
        Assert.Equal("halden_point", key("halden_point"));
        index = TestPlaces.Index();
        Assert.Equal("HaldenPoint", key("halden_point"));
    }

    [Fact]
    public void OfAndKeyOf_ARoutesStart_AreFoundByTheExactName_AndANameTwoPlacesShareIsKept()
    {
        IReadOnlyList<PlaceIndex> stores = [TestPlaces.Index()];

        Assert.Equal(("Lowport", "Lowport"), (StopNames.Of("lowport", stores), StopNames.KeyOf("lowport", stores)));
        Assert.Equal(("Kesh Gateway", "KeshGateway"), (StopNames.Of("Kesh Gateway", stores), StopNames.KeyOf("Kesh Gateway", stores)));

        // So the entity name and the start of one station are one stop.
        Assert.Equal(StopNames.KeyOf("OOC_Kesh_Gateway", stores), StopNames.KeyOf("Kesh Gateway", stores));

        // In two systems, and never by the fuzzy steps.
        Assert.Equal("Corvid Gateway", StopNames.KeyOf("Corvid Gateway", stores));
        Assert.Equal("Kesh Gatewy", StopNames.KeyOf("Kesh Gatewy", stores));
    }

    [Theory]
    [InlineData("Lowport", null, true)]
    [InlineData("Kesh Gateway", null, true)]
    [InlineData("Miller's Rest", null, true)]
    [InlineData("Corvid Gateway", "corvid_gateway_tarn", true)]
    [InlineData("Corvid Gateway", null, false)]
    [InlineData("Ostrin II", null, false)]
    [InlineData("Varra", null, false)]
    [InlineData("Ostrin", null, false)]
    [InlineData("Ostrin System", null, false)]
    public void NamesStop_OnlyACityAStationOrAnOutpostTheStoreFinds_NamesAStop(string start, string? target, bool names) =>
        Assert.Equal(names, StopNames.NamesStop(start, target, TestPlaces.Index()));

    [Fact]
    public void StartsThrough_NoStore_NamesNoStop()
    {
        PlaceIndex? index = null;
        var starts = StopNames.StartsThrough(() => index);

        Assert.False(starts("Lowport", null));
        Assert.False(StopNames.StartsThrough([])("Lowport", null));
        index = TestPlaces.Index();
        Assert.True(starts("Lowport", null));
        Assert.True(StopNames.StartsThrough([TestPlaces.Index()])("Lowport", null));
    }

    [Fact]
    public void Through_AStoreThatComesAndGoes_NamesOnlyWhileThereIsOne()
    {
        PlaceIndex? index = null;
        var name = StopNames.Through(() => index);

        Assert.Equal("halden_point", name("halden_point"));
        index = TestPlaces.Index();
        Assert.Equal("Halden Point", name("halden_point"));
    }

    [Fact]
    public void Stores_ReadsEveryStoreLiveFirst_AndLeavesOutOneThatCantBeRead()
    {
        var store = TestPlaces.Store();
        PlaceStoreFile.Write(PlaceStoreFile.PathFor(_folder, "PTU"), store with { Channel = "PTU", Places = [.. store.Places.Select(p => p with { Name = "PTU " + p.Name })] });
        PlaceStoreFile.Write(PlaceStoreFile.PathFor(_folder, "LIVE"), store);
        File.WriteAllText(PlaceStoreFile.PathFor(_folder, "HOTFIX"), """{"format": 1, "places": [""");

        var stores = StopNames.Stores(_folder);

        Assert.Equal(["LIVE", "PTU"], stores.Select(s => s.Store.Channel));
        Assert.Equal("Halden Point", StopNames.Of("halden_point", stores));
        Assert.Empty(StopNames.Stores(Path.Combine(_folder, "nowhere")));
    }
}
