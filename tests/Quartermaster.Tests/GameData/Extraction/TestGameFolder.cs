using System.IO.Compression;
using System.Text;
using Quartermaster.Tests.GameData.Archive;
using Quartermaster.Tests.GameData.DataForge;
using static Quartermaster.Tests.GameData.DataForge.TestDataForge;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>
/// A made-up channel's folder for the game data: a <c>Data.p4k</c> holding a made-up DataForge database of places and
/// ships, English text and object containers, and a <c>build_manifest.id</c>, with no bytes from the game (DEV-7).
/// </summary>
internal static class TestGameFolder
{
    public static readonly Guid Star = new("10000000-0000-0000-0000-000000000001");
    public static readonly Guid Planet = new("10000000-0000-0000-0000-000000000002");
    public static readonly Guid Outpost = new("10000000-0000-0000-0000-000000000003");
    public static readonly Guid Hidden = new("10000000-0000-0000-0000-000000000004");
    public static readonly Guid Template = new("10000000-0000-0000-0000-000000000005");
    public static readonly Guid Beacon = new("10000000-0000-0000-0000-000000000006");

    public const string Manifest = """{ "Data": { "Branch": "sc-alpha-9.9.0", "Version": "9.9.1.1", "RequestedP4ChangeNum": "1234567" } }""";

    /// <summary>
    /// Writes the archive, and the manifest unless <paramref name="withManifest"/> is false, into <paramref name="channelFolder"/>.
    /// </summary>
    public static void Write(string channelFolder, bool withDatabase = true, bool withManifest = true, bool brokenPivot = false)
    {
        var (database, shipText, keshProvider, deepProvider) = Database();
        var files = new List<TestArchive.File>
        {
            new(@"Data\Localization\english\global.ini", Encoding.UTF8.GetBytes("﻿Sun_Name=Ostrin\r\nKesh_Name=Kesh\r\nRest_Name,P=Miller's Rest\r\nOdd_Name=Odd Spot\r\nTemplate_Name=Template\r\nKesh_Desc=A wet world.\\nKnown for <EM4>rain</EM4> and ~mission(Contractor|Name) storms, 40 days a year.\r\nShared_Desc=A place in the system.\r\n" + shipText)),
            new(@"Data\ObjectContainers\PU\system\ostrin\ostrinsystem.socpak", Container("ostrinsystem", $"""
                <Child name="Data/ObjectContainers/PU/system/ostrin/star.socpak" pos="0,0,0" starMapRecord="{Star}" entityName="Ostrin_Star" />
                <Child name="Data/ObjectContainers/PU/loc/kesh.socpak" external="1" pos="1000,0,0" rot="0.70710678118654752,0,0,0.70710678118654752" starMapRecord="{Planet}" entityName="Kesh_Planet">
                  <ChildObjectContainers>
                    <Child name="inline" pos="0,0,5" starMapRecord="{Planet}" entityName="kesh_planet_alias" />
                  </ChildObjectContainers>
                </Child>
                """), Method: 0),
            new(@"Data\ObjectContainers\PU\loc\kesh.socpak", Container("kesh", $"""
                <Child name="Data/ObjectContainers/PU/loc/rest.socpak" pos="10,0,0" starMapRecord="{Outpost}" entityName="Outpost_Rest" />
                <Child name="Data/ObjectContainers/PU/loc/deeper.socpak" external="1" pos="0,0,0" starMapRecord="{Outpost}" />
                """, keshProvider, brokenPivot)),
            new(@"Data\ObjectContainers\PU\loc\deeper.socpak", Container("deeper", $"""
                <Child name="x" pos="1,1,1" starMapRecord="{Hidden}" entityName="Too_Deep" />
                """, deepProvider)),
        };
        if (withDatabase)
        {
            files.Add(new(@"Data\Game2.dcb", database));
        }

        File.WriteAllBytes(Path.Combine(channelFolder, "Data.p4k"), TestArchive.Write([.. files]));
        if (withManifest)
        {
            File.WriteAllText(Path.Combine(channelFolder, "build_manifest.id"), Manifest);
        }
    }

    /// <summary>
    /// A container of <paramref name="children"/>, whose body's <c>pivot.entxml</c> names <paramref name="provider"/>, a
    /// mining provider, when given, or is no XML when <paramref name="broken"/>.
    /// </summary>
    private static byte[] Container(string stem, string children, Guid? provider = null, bool broken = false)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry(stem + ".xml").Open()))
            {
                writer.Write($"<ObjectContainer><ChildObjectContainers>{children}</ChildObjectContainers></ObjectContainer>");
            }

            if (provider is { } preset)
            {
                using var pivot = new StreamWriter(zip.CreateEntry(stem + "/pivot.entxml").Open());
                pivot.Write(broken
                    ? "<Entity Name="
                    : $"""<Entity Name="{stem}"><PropertiesDataCore><HarvestableProviderComponent __type="HarvestableProviderParams" preset="{preset}" /></PropertiesDataCore></Entity>""");
            }
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// The database, with the places' records, two ships of one name whose cargo differs, one naming an item the
    /// database lacks, a shop's item and one the extraction can't read, the item's blueprint in a pool with an entry
    /// naming no record, a contract, two mining providers, one in Kesh's container and one in a container too deep to
    /// open, and the English text that names them.
    /// </summary>
    private static (byte[] Database, string ShipText, Guid KeshProvider, Guid DeepProvider) Database()
    {
        var dataForge = new TestDataForge();
        var type = dataForge.Struct("StarMapObjectType", -1, new Field("name", StringType));
        var amenity = dataForge.Struct("StarMapAmenityTypeEntry", -1, new Field("name", StringType));
        var place = dataForge.Struct(
            "StarMapObject",
            -1,
            new Field("name", LocaleType),
            new Field("type", ReferenceType),
            new Field("parent", ReferenceType),
            new Field("amenities", ReferenceType, IsArray: true),
            new Field("hideInStarmap", BooleanType),
            new Field("description", LocaleType));

        Guid Type(string name) => dataForge.Record($"StarMapObjectType.{name}", type, dataForge.Instance(type, name));
        Guid Amenity(string name) => dataForge.Record($"StarMapAmenityTypeEntry.{name.Replace(' ', '_')}", amenity, dataForge.Instance(amenity, name));
        var star = Type("Star");
        var planet = Type("Planet");
        var outpost = Type("Outpost");
        var weird = Type("Weird");
        var services = Amenity("Vehicle Services");
        var buyRent = Amenity("Buy and Rent Vehicles");
        var hats = Amenity("Sell Hats");

        void Place(string key, Guid id, string name, Guid kind, Guid parent, Guid[] amenities, bool hidden = false, string description = "") =>
            dataForge.Record(
                $"StarMapObject.{key}",
                place,
                dataForge.Instance(place, name, new Ref(kind), new Ref(parent), amenities.Select(a => (object?)new Ref(a)).ToArray(), hidden, description),
                id);

        // Kesh's description is its own; the other three share one, a template that none keeps.
        Place("Ostrin", Star, "@Sun_Name", star, Guid.Empty, [], description: "@Shared_Desc");
        Place("Kesh", Planet, "@Kesh_Name", planet, Star, [], description: "@Kesh_Desc");
        Place("Rest", Outpost, "@Rest_Name", outpost, Planet, [services, buyRent, hats, Guid.Empty], description: "@Shared_Desc");
        Place("Odd", Hidden, "@Odd_Name", weird, Star, [], hidden: true, description: "@Shared_Desc");
        Place("Template", Template, "@Template_Name", outpost, Guid.Empty, []);
        Place("Beacon", Beacon, "@No_Such_Key", outpost, Planet, []);

        var ships = new TestShips(dataForge);
        var maker = ships.Manufacturer("ANVL", "Anvil Aerospace");
        var grid = ships.Grid("Grid_Test", 2.5f, 2.5f, 2.5f);
        ships.Ship("ANVL_Asgard", "Anvil Asgard", maker, loadout: [new(grid), new(Guid.NewGuid())]);
        ships.Ship("ANVL_Asgard_BIS2950", "Anvil Asgard", maker);
        var helmet = ships.NamedItem("Helmet_Test", "Char_Armor_Helmet", "Test Helmet", purchasable: true);
        ships.Pool("Pool_Test", ships.Blueprint("BP_Helmet", helmet), Guid.NewGuid());
        ships.NamedItem("SHLD_Changed", "Shield", "Changed", purchasable: true, parts: ships.ChangedShield());
        var contracts = new TestContracts(dataForge, ships);
        var ladder = contracts.Ladder("FactionReputationScope", "Reputation", contracts.Standing("Rank0", "Neutral", 0));
        var faction = contracts.Faction("Test_Faction", "Test Faction");
        contracts.Career("Test_Generator", faction, ladder, [contracts.AtLocation(Outpost)], [new("Test_Contract", Min: Guid.NewGuid())]);
        contracts.Legacy("Test_Legacy", [new("Test_Legacy_Contract", Faction: faction, Ladder: ladder, Standing: Guid.NewGuid(), Place: Outpost)]);
        var mining = new TestMining(dataForge, ships);
        var rock = mining.Harvestable("Kesh_Rock", mining.Rock("Kesh_Rock", "Kesh Rock (Raw)", new TestMining.Part(mining.Ore("Ore_Kesh"), 10, 20)));
        var keshProvider = mining.Provider("HPP_Kesh", new TestMining.Group("SpaceShip_Mineables", (rock, 1)));
        var deepProvider = mining.Provider("HPP_Deep");
        mining.Refining("Test_Refining", "Test Method", "Slow", "Careful");
        return (dataForge.Write(), ships.TextLines, keshProvider, deepProvider);
    }
}
