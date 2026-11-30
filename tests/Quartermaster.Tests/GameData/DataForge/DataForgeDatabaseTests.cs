using Quartermaster.GameData.DataForge;
using static Quartermaster.Tests.GameData.DataForge.TestDataForge;

namespace Quartermaster.Tests.GameData.DataForge;

public class DataForgeDatabaseTests
{
    private static readonly Guid RepairId = new("8e9a4c1d-2b3f-4a5e-9c7d-0f1e2d3c4b5a");
    private static readonly Guid StationId = new("0a1b2c3d-4e5f-6071-8293-a4b5c6d7e8f9");

    [Fact]
    public void Read_ADatabase_GivesTheRecordsOfAStruct()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());

        var places = database.RecordsOf("StarMapObject");

        Assert.Equal(["StarMapObject.Star", "StarMapObject.Station"], places.Select(record => record.Name));
        Assert.Single(database.RecordsOf("StarMapAmenityTypeEntry"));
        Assert.Empty(database.RecordsOf("NoSuchStruct"));
        Assert.Equal(4, database.RecordCount);
    }

    [Fact]
    public void Read_ARecord_GivesItsFileNameAndGuidInDataForgesOrder()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());

        var station = Assert.Single(database.RecordsOf("StarMapObject"), record => record.Name == "StarMapObject.Station");

        Assert.Equal(StationId, station.Id);
        Assert.Equal("libs/foundry/records/starmapobject.station.xml", station.FileName);
        Assert.Equal("StarMapObject", station.StructName);
        Assert.Same(station, database.Find(StationId));
        Assert.Null(database.Find(Guid.NewGuid()));
    }

    [Fact]
    public void Read_AnInstance_GivesItsParentsFieldsBeforeItsOwn()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());

        var station = database.Find(StationId)!.Instance;

        Assert.Equal("@Station_Name", station.GetString("name"));
        Assert.Equal(7, station.GetInt32("tag"));
        Assert.True(station.GetBoolean("hideInStarmap"));
        Assert.Equal(12.5f, station.GetSingle("size"));
        Assert.Equal(1.25e9, station.GetDouble("radius"));
        Assert.Equal(42u, station.GetUInt32("flags"));
        Assert.Equal(RepairId, station.GetGuid("token"));
        Assert.Equal("Medium", station.GetString("band"));
    }

    [Fact]
    public void Read_References_ResolveToRecords()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());

        var station = database.Find(StationId)!.Instance;

        Assert.Equal("StarMapObject.Star", station.GetReference("parent")?.Name);
        Assert.Null(database.RecordsOf("StarMapObject")[0].Instance.GetReference("parent"));
        var amenities = station.GetReferences("amenities");
        Assert.Equal(2, amenities.Count);
        Assert.Equal("Vehicle Services", amenities[0]!.Instance.GetString("name"));
        Assert.Null(amenities[1]);
    }

    [Fact]
    public void Read_ClassesPointersAndStringArrays_GiveTheirValues()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());

        var station = database.Find(StationId)!.Instance;

        Assert.Equal(3.0f, station.GetClass("offset").GetSingle("x"));
        Assert.Equal([1.0f, 2.0f], station.GetClasses("points").Select(point => point.GetSingle("x")));
        Assert.Equal(2.0f, station.GetPointer("anchor")!.GetSingle("x"));
        Assert.Null(database.RecordsOf("StarMapObject")[0].Instance.GetPointer("anchor"));
        Assert.Equal(["alpha", "beta"], station.GetStrings("tags"));
        Assert.Equal("Vector", station.GetClass("offset").StructName);
    }

    [Fact]
    public void Read_AFieldTheStructLacks_ThrowsNamingIt()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());
        var station = database.Find(StationId)!.Instance;

        var error = Assert.Throws<InvalidDataException>(() => station.GetString("nickname"));

        Assert.Contains("StarMapObject has no field nickname", error.Message, StringComparison.Ordinal);
        Assert.False(station.HasField("nickname"));
        Assert.True(station.HasField("tag"));
    }

    [Fact]
    public void Read_AFieldReadAsAnotherType_Throws()
    {
        var database = DataForgeDatabase.Read(MadeUp().Write());
        var station = database.Find(StationId)!.Instance;

        Assert.Throws<InvalidDataException>(() => station.GetBoolean("name"));
        Assert.Throws<InvalidDataException>(() => station.GetReference("amenities"));
    }

    [Fact]
    public void Read_AnotherVersion_IsRefusedNamingIt()
    {
        var error = Assert.Throws<InvalidDataException>(() => DataForgeDatabase.Read(MadeUp(version: 9).Write()));

        Assert.Contains("version 9", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_DataThatDoesNotEndAtTheFilesEnd_IsRefused()
    {
        var error = Assert.Throws<InvalidDataException>(() => DataForgeDatabase.Read(MadeUp(trailingBytes: 4).Write()));

        Assert.Contains("not at the file's end", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_AFileCutShort_IsRefused()
    {
        var bytes = MadeUp().Write();

        Assert.Throws<InvalidDataException>(() => DataForgeDatabase.Read(bytes[..^10]));
        Assert.Throws<InvalidDataException>(() => DataForgeDatabase.Read(bytes[..40]));
    }

    private static TestDataForge MadeUp(int version = 8, int trailingBytes = 0)
    {
        var dataForge = new TestDataForge { Version = version, TrailingBytes = trailingBytes };
        var vector = dataForge.Struct("Vector", -1, new Field("x", SingleType));
        var amenity = dataForge.Struct("StarMapAmenityTypeEntry", -1, new Field("name", StringType));
        var named = dataForge.Struct("Named", -1, new Field("name", LocaleType), new Field("tag", Int32Type));
        var place = dataForge.Struct(
            "StarMapObject",
            named,
            new Field("hideInStarmap", BooleanType),
            new Field("size", SingleType),
            new Field("radius", DoubleType),
            new Field("flags", UInt32Type),
            new Field("token", GuidType),
            new Field("band", EnumChoiceType),
            new Field("parent", ReferenceType),
            new Field("amenities", ReferenceType, IsArray: true),
            new Field("offset", ClassType, Struct: vector),
            new Field("points", ClassType, IsArray: true, Struct: vector),
            new Field("anchor", StrongPointerType, Struct: vector),
            new Field("tags", StringType, IsArray: true));

        dataForge.Instance(vector, 1.0f);
        dataForge.Instance(vector, 2.0f);
        dataForge.Record("StarMapAmenityTypeEntry.VehicleServices", amenity, dataForge.Instance(amenity, "Vehicle Services"), RepairId);

        var star = dataForge.Instance(
            place, "@Star_Name", 1, false, 0f, 0d, 0u, Guid.Empty, "Large",
            new Ref(Guid.Empty), Array.Empty<object?>(), new object?[] { 0f }, new Run(0, 0), new Ptr(-1, 0), Array.Empty<object?>());
        var starId = dataForge.Record("StarMapObject.Star", place, star);
        var station = dataForge.Instance(
            place, "@Station_Name", 7, true, 12.5f, 1.25e9, 42u, RepairId, "Medium",
            new Ref(starId), new object?[] { new Ref(RepairId), new Ref(Guid.NewGuid()) }, new object?[] { 3.0f }, new Run(0, 2), new Ptr(vector, 1), new object?[] { "alpha", "beta" });
        dataForge.Record("StarMapObject.Station", place, station, StationId);
        dataForge.Record("Named.Plain", named, dataForge.Instance(named, "@Plain", 0));
        return dataForge;
    }
}
