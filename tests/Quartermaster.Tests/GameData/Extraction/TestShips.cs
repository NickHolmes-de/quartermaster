using System.Text;
using Quartermaster.GameData.DataForge;
using Quartermaster.GameData.Extraction;
using Quartermaster.Tests.GameData.DataForge;
using static Quartermaster.Tests.GameData.DataForge.TestDataForge;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>
/// A made-up DataForge database of vehicle and item records, laid out as the game's are (docs/game-data.md "Ships"), and
/// the English text that names them, with no bytes from the game (DEV-7).
/// </summary>
internal sealed class TestShips
{
    private static readonly Ptr None = new(-1, 0);

    private readonly TestDataForge _db;
    private readonly StringBuilder _text = new();
    private readonly int _entity;
    private readonly int _attach;
    private readonly int _vehicle;
    private readonly int _manufacturer;
    private readonly int _inventory;
    private readonly int _inventoryParams;
    private readonly int _standard;
    private readonly int _centi;
    private readonly int _resources;
    private readonly int _entry;
    private readonly int _manual;
    private readonly int _file;
    private readonly int _defaultLoadout;
    private readonly Guid _inert;
    private readonly Guid _ice;

    /// <param name="db">The database to add the records to, such as a made-up channel's; a new one when null.</param>
    public TestShips(TestDataForge? db = null)
    {
        _db = db ?? new TestDataForge();
        var itemDefinition = _db.Struct("SItemDefinition", -1, new Field("Type", EnumChoiceType), new Field("SubType", EnumChoiceType));
        _attach = _db.Struct("SAttachableComponentParams", -1, new Field("AttachDef", ClassType, Struct: itemDefinition));
        _vehicle = _db.Struct(
            "VehicleComponentParams",
            -1,
            new Field("manufacturer", ReferenceType),
            new Field("crewSize", Int32Type),
            new Field("vehicleName", LocaleType),
            new Field("vehicleCareer", LocaleType),
            new Field("vehicleRole", LocaleType));
        var localization = _db.Struct("SCItemLocalization", -1, new Field("Name", LocaleType));
        _manufacturer = _db.Struct("SCItemManufacturer", -1, new Field("Localization", ClassType, Struct: localization));
        var vec3 = _db.Struct("Vec3", -1, new Field("x", SingleType), new Field("y", SingleType), new Field("z", SingleType));
        _inventory = _db.Struct("InventoryContainer", -1, new Field("interiorDimensions", ClassType, Struct: vec3));
        _inventoryParams = _db.Struct("SCItemInventoryContainerComponentParams", -1, new Field("containerParams", ReferenceType));
        _standard = _db.Struct("SStandardCargoUnit", -1, new Field("standardCargoUnits", SingleType));
        _centi = _db.Struct("SCentiCargoUnit", -1, new Field("centiSCU", Int32Type));
        var resourceType = _db.Struct("ResourceType", -1, new Field("displayName", LocaleType));
        _resources = _db.Struct(
            "ResourceContainer",
            -1,
            new Field("capacity", StrongPointerType, Struct: _standard),
            new Field("inclusiveResources", ReferenceType, IsArray: true));
        // A pointer's own value names the struct it points to, so the entry's nested loadout needs no struct of its own here.
        _entry = _db.Struct(
            "SItemPortLoadoutEntryParams",
            -1,
            new Field("itemPortName", StringType),
            new Field("entityClassName", StringType),
            new Field("entityClassReference", ReferenceType),
            new Field("loadout", StrongPointerType));
        _manual = _db.Struct("SItemPortLoadoutManualParams", -1, new Field("entries", ClassType, IsArray: true, Struct: _entry));
        _file = _db.Struct("SItemPortLoadoutXMLParams", -1, new Field("loadoutPath", StringType));
        _defaultLoadout = _db.Struct("SEntityComponentDefaultLoadoutParams", -1, new Field("loadout", StrongPointerType, Struct: _manual));
        _entity = _db.Struct("EntityClassDefinition", -1, new Field("Components", StrongPointerType, IsArray: true));
        _inert = _db.Record("ResourceType.InertMaterials", resourceType, _db.Instance(resourceType, "@inert"));
        _ice = _db.Record("ResourceType.Raw_Ice", resourceType, _db.Instance(resourceType, "@ice"));
    }

    /// <summary>A port of a loadout: the item by reference, or by class, or neither for an empty port, and its own nested loadout.</summary>
    public sealed record Entry(Guid? Reference = null, string ClassName = "", Entry[]? Nested = null);

    /// <summary>Adds a line of the English text.</summary>
    public TestShips Text(string key, string value)
    {
        _text.Append(key).Append('=').Append(value).Append("\r\n");
        return this;
    }

    public Guid Manufacturer(string code, string name)
    {
        Text($"manufacturer_Name{code}", name);
        return _db.Record($"SCItemManufacturer.{code}", _manufacturer, _db.Instance(_manufacturer, new object?[] { new object?[] { $"@manufacturer_Name{code}" } }));
    }

    /// <summary>A cargo grid whose inventory container is <paramref name="x"/> by <paramref name="y"/> by <paramref name="z"/> metres.</summary>
    public Guid Grid(string itemClass, float x, float y, float z)
    {
        var container = _db.Record($"InventoryContainer.{itemClass}", _inventory, _db.Instance(_inventory, new object?[] { new object?[] { x, y, z } }));
        return Entity(itemClass, Attach("CargoGrid"), new Ptr(_inventoryParams, _db.Instance(_inventoryParams, new Ref(container))));
    }

    /// <summary>A fuel tank of <paramref name="type"/>, <c>FuelTank</c> or <c>QuantumFuelTank</c>, of <paramref name="scu"/> SCU.</summary>
    public Guid Tank(string itemClass, string type, float scu) =>
        Entity(itemClass, Attach(type), Resources(new Ptr(_standard, _db.Instance(_standard, scu)), []));

    /// <summary>A container of <paramref name="centiScu"/> hundredths of an SCU, holding inert materials or only ice.</summary>
    public Guid Container(string itemClass, int centiScu, bool inert = true) =>
        Entity(itemClass, Attach("Container"), Resources(new Ptr(_centi, _db.Instance(_centi, centiScu)), inert ? [_ice, _inert] : [_ice]));

    /// <summary>An item of <paramref name="type"/>, with a default loadout of its own when <paramref name="loadout"/> is given.</summary>
    public Guid Item(string itemClass, string type, params Entry[] loadout) =>
        loadout.Length == 0 ? Entity(itemClass, Attach(type)) : Entity(itemClass, Attach(type), DefaultLoadout(Manual(loadout)));

    /// <summary>A vehicle, named by <c>@vehicle_Name&lt;class&gt;</c> when <paramref name="name"/> is given, with its stock loadout.</summary>
    public Guid Ship(string shipClass, string? name, Guid maker, int crew = 1, string subType = "Vehicle_Spaceship", params Entry[] loadout) =>
        Vehicle(shipClass, name, maker, crew, subType, Manual(loadout));

    /// <summary>A vehicle whose stock loadout is in a file, which is encrypted.</summary>
    public Guid ShipWithFileLoadout(string shipClass, string name, Guid maker) =>
        Vehicle(shipClass, name, maker, 1, "Vehicle_Spaceship", new Ptr(_file, _db.Instance(_file, "Scripts/Loadouts/x.xml")));

    /// <summary>A vehicle whose vehicle parameters, of a struct a patch changed, have its name but no crew.</summary>
    public Guid ShipWithoutCrew(string shipClass, string name)
    {
        Text($"vehicle_Name{shipClass}", name);
        var changed = _db.Struct("VehicleComponentParams", -1, new Field("vehicleName", LocaleType));
        return Entity(shipClass, Attach("NOITEM_Vehicle", "Vehicle_Spaceship"), new Ptr(changed, _db.Instance(changed, $"@vehicle_Name{shipClass}")));
    }

    /// <summary>The English text's lines that name the records, each ending in CR LF.</summary>
    public string TextLines => _text.ToString();

    public (DataForgeDatabase Records, GlobalIni Names) Build() =>
        (DataForgeDatabase.Read(_db.Write()), GlobalIni.Parse(Encoding.UTF8.GetBytes(_text.ToString())));

    private Guid Vehicle(string shipClass, string? name, Guid maker, int crew, string subType, Ptr loadout)
    {
        if (name is not null)
        {
            Text($"vehicle_Name{shipClass}", name);
        }

        Text("vehicle_focus_combat", "Combat").Text("vehicle_class_dropship", "<= PLACEHOLDER =>");
        var vehicle = new Ptr(_vehicle, _db.Instance(_vehicle, new Ref(maker), crew, $"@vehicle_Name{shipClass}", "@vehicle_focus_combat", "@vehicle_class_dropship"));
        return Entity(shipClass, Attach("NOITEM_Vehicle", subType), vehicle, DefaultLoadout(loadout));
    }

    private Ptr Attach(string type, string subType = "UNDEFINED") =>
        new(_attach, _db.Instance(_attach, new object?[] { new object?[] { type, subType } }));

    private Ptr Resources(Ptr capacity, Guid[] resources) =>
        new(_resources, _db.Instance(_resources, capacity, resources.Select(r => (object?)new Ref(r)).ToArray()));

    private Ptr DefaultLoadout(Ptr loadout) => new(_defaultLoadout, _db.Instance(_defaultLoadout, loadout));

    /// <summary>A manual loadout: each entry's nested loadout first, so that this one's entries are a run of their own.</summary>
    private Ptr Manual(Entry[] entries)
    {
        var values = entries
            .Select(e => new object?[] { "hardpoint", e.ClassName, new Ref(e.Reference ?? Guid.Empty), e.Nested is null ? None : Manual(e.Nested) })
            .ToList();
        var first = -1;
        foreach (var value in values)
        {
            var index = _db.Instance(_entry, value);
            first = first < 0 ? index : first;
        }

        return new Ptr(_manual, _db.Instance(_manual, new Run(Math.Max(first, 0), values.Count)));
    }

    private Guid Entity(string entityClass, params Ptr[] components) =>
        _db.Record($"EntityClassDefinition.{entityClass}", _entity, _db.Instance(_entity, new object?[] { components.Select(c => (object?)c).ToArray() }));
}
