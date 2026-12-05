using System.Globalization;
using Quartermaster.GameData.DataForge;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The ships a player may own, from the DataForge database's vehicle records and <c>global.ini</c> (docs/game-data.md
/// "Ships", docs/universe-store.md "Ships"): each with its names, its crew, and its cargo, ore hold and tanks summed over
/// its flattened stock loadout, and the loadout's components, ship's guns and missiles. An entry naming a record the
/// database lacks, or a loadout in an encrypted file, is left out and counted, never read (ADR 0024).
/// </summary>
public static class ShipsExtraction
{
    /// <summary>The kind of a ship whose <c>AttachDef.SubType</c> is <c>Vehicle_Spaceship</c>.</summary>
    public const string Spaceship = "spaceship";

    /// <summary>The kind of a ship whose <c>AttachDef.SubType</c> is <c>Vehicle_GroundVehicle</c>.</summary>
    public const string GroundVehicle = "ground vehicle";

    private const string EntityStruct = "EntityClassDefinition";
    private const string ManualLoadout = "SItemPortLoadoutManualParams";
    private const string FileLoadout = "SItemPortLoadoutXMLParams";

    // A cargo grid's cell, one SCU, in metres.
    private const double CellMetres = 1.25;

    // How deep a loadout nests at most, beside the check that no item is followed twice on one path.
    private const int DeepestLoadout = 16;

    /// <summary>
    /// The parts of a class, between its underscores, that mark a copy no player owns, compared without case: AI crews,
    /// templates, unmanned, derelict, test and showroom copies, the copies missions use, and records that are no ship.
    /// </summary>
    internal static IReadOnlySet<string> DroppedParts { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "PU", "AI",
        "Template",
        "Unmanned",
        "Derelict", "Wreck", "NoDebris", "Lootable",
        "Display",
        "Test", "Temp", "BMBRCK", "Tutorial", "Teach",
        "Boarded", "Hijacked", "Mission", "Drug", "Prison", "NoCrimesAgainst", "Tier", "Indestructible", "NoInterior",
        "SalvageableDebris", "EAObjectiveDestructable", "Probe", "Sentry",
    };

    // The item types ship_loadouts keeps: the components' types, ship's guns and missiles.
    private static readonly HashSet<string> LoadoutTypes = new(StringComparer.Ordinal)
    {
        "PowerPlant", "Shield", "Cooler", "QuantumDrive", "JumpDrive", "Radar", "FuelTank", "QuantumFuelTank", "WeaponGun", "Missile",
    };

    /// <summary>Whether a record of <paramref name="shipClass"/> is a copy no player owns, by <see cref="DroppedParts"/>.</summary>
    internal static bool IsCopy(string shipClass) => shipClass.Split('_').Any(DroppedParts.Contains);

    /// <summary>The kept ships of <paramref name="records"/>, named from <paramref name="names"/>.</summary>
    internal static ShipsResult Build(DataForgeDatabase records, GlobalIni names)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        var entities = records.RecordsOf(EntityStruct);
        var byClass = new Dictionary<string, DataForgeRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in entities)
        {
            byClass.TryAdd(ClassOf(entity), entity);
        }

        var loadouts = new Loadouts(records, byClass);
        var ships = new List<ExtractedShip>();
        var unreadable = 0;
        foreach (var record in entities)
        {
            // A record a patch changed so that a field is gone or of another type is left out and counted, so that the
            // places and the other ships are still written.
            try
            {
                if (Component(record, "VehicleComponentParams") is not { } vehicle
                    || IsCopy(ClassOf(record))
                    || names.ResolveName(vehicle.GetString("vehicleName")) is not { } name)
                {
                    continue;
                }

                ships.Add(Ship(record, vehicle, name, names, loadouts));
            }
            catch (InvalidDataException)
            {
                unreadable++;
            }
        }

        // The stock record of each name: the shortest class, then the first in ordinal order.
        var stock = ships
            .GroupBy(ship => ship.Name, StringComparer.Ordinal)
            .Select(group => group.OrderBy(ship => ship.Class.Length).ThenBy(ship => ship.Class, StringComparer.Ordinal).First().Class)
            .ToHashSet(StringComparer.Ordinal);
        var disagreeing = ships
            .GroupBy(ship => ship.Name, StringComparer.Ordinal)
            .Count(group => group.Select(Figures).Distinct().Skip(1).Any());
        return new ShipsResult(
            [.. ships.Select(ship => ship with { Stock = stock.Contains(ship.Class) })],
            disagreeing,
            loadouts.Missing,
            loadouts.Encrypted,
            unreadable);
    }

    private static ExtractedShip Ship(DataForgeRecord record, DataForgeInstance vehicle, string name, GlobalIni names, Loadouts loadouts)
    {
        var items = loadouts.Flatten(record);
        double? cargo = null, ore = null, hydrogen = null, quantum = null;
        var kept = new List<string>();
        foreach (var item in items)
        {
            var facts = loadouts.Facts(item);
            switch (facts.Type)
            {
                case "CargoGrid":
                    cargo = Add(cargo, facts.Cells);
                    break;
                case "Container" when facts.HoldsOre:
                    ore = Add(ore, facts.Capacity);
                    break;
                case "FuelTank":
                    hydrogen = Add(hydrogen, facts.Capacity);
                    break;
                case "QuantumFuelTank":
                    quantum = Add(quantum, facts.Capacity);
                    break;
            }

            if (facts.Type is { } type && LoadoutTypes.Contains(type))
            {
                kept.Add(ClassOf(item));
            }
        }

        var subType = Component(record, "SAttachableComponentParams")?.GetClass("AttachDef").GetString("SubType");
        var maker = vehicle.GetReference("manufacturer")?.Instance is { } manufacturer && manufacturer.HasField("Localization")
            ? names.ResolveName(manufacturer.GetClass("Localization").GetString("Name"))
            : null;
        return new ExtractedShip(
            ClassOf(record),
            name,
            Stock: false,
            subType switch
            {
                "Vehicle_Spaceship" => Spaceship,
                "Vehicle_GroundVehicle" => GroundVehicle,
                _ => null,
            },
            maker,
            names.ResolveName(vehicle.GetString("vehicleCareer")),
            names.ResolveName(vehicle.GetString("vehicleRole")),
            vehicle.GetInt32("crewSize"),
            Rounded(cargo),
            Rounded(ore),
            Rounded(hydrogen),
            Rounded(quantum),
            kept);
    }

    private static double? Add(double? sum, double? value) => value is { } add ? (sum ?? 0) + add : sum;

    // Rounded past any figure the store says, so that a single-precision sum's noise is gone and two records compare.
    private static double? Rounded(double? value) => value is { } v ? Math.Round(v, 6, MidpointRounding.AwayFromZero) : null;

    private static (int?, double?, double?, double?, double?) Figures(ExtractedShip ship) =>
        (ship.CrewCount, ship.CargoScu, ship.OreScu, ship.HydrogenScu, ship.QuantumFuelScu);

    /// <summary>A record's name without its struct: <c>EntityClassDefinition.ANVL_Asgard</c> is <c>ANVL_Asgard</c>.</summary>
    private static string ClassOf(DataForgeRecord record) =>
        record.Name.StartsWith(EntityStruct + ".", StringComparison.Ordinal) ? record.Name[(EntityStruct.Length + 1)..] : record.Name;

    /// <summary>The first of a record's components of the struct <paramref name="structName"/>, or null.</summary>
    private static DataForgeInstance? Component(DataForgeRecord record, string structName) =>
        record.Instance.HasField("Components")
            ? record.Instance.GetPointers("Components").FirstOrDefault(c => c?.StructName == structName)
            : null;

    /// <summary>What a ship's sums read of an item: its type, its cargo grid's cells, and its resource container's capacity.</summary>
    private sealed record ItemFacts(string? Type, double? Cells, double? Capacity, bool HoldsOre);

    /// <summary>The stock loadouts, flattened, with each item's facts read once, and what was left out counted.</summary>
    private sealed class Loadouts(DataForgeDatabase records, Dictionary<string, DataForgeRecord> byClass)
    {
        private readonly Dictionary<Guid, ItemFacts> _facts = [];

        /// <summary>The entries that named a record the database lacks.</summary>
        public int Missing { get; private set; }

        /// <summary>The loadouts in an encrypted file.</summary>
        public int Encrypted { get; private set; }

        /// <summary>
        /// The items of <paramref name="ship"/>'s stock loadout, one for each filled port, nested loadouts included: an
        /// entry's own nested loadout where it has one, else its item's own default loadout.
        /// </summary>
        public List<DataForgeRecord> Flatten(DataForgeRecord ship)
        {
            var items = new List<DataForgeRecord>();
            Walk(DefaultLoadout(ship), items, [ship.Id]);
            return items;
        }

        public ItemFacts Facts(DataForgeRecord item)
        {
            if (!_facts.TryGetValue(item.Id, out var facts))
            {
                _facts.Add(item.Id, facts = Read(item));
            }

            return facts;
        }

        private static DataForgeInstance? DefaultLoadout(DataForgeRecord record) =>
            Component(record, "SEntityComponentDefaultLoadoutParams")?.GetPointer("loadout");

        private static ItemFacts Read(DataForgeRecord item)
        {
            var type = Component(item, "SAttachableComponentParams")?.GetClass("AttachDef").GetString("Type");
            double? cells = null;
            if (type == "CargoGrid"
                && Component(item, "SCItemInventoryContainerComponentParams")?.GetReference("containerParams") is { } container)
            {
                var size = container.Instance.GetClass("interiorDimensions");
                cells = Cells(size.GetSingle("x")) * Cells(size.GetSingle("y")) * Cells(size.GetSingle("z"));
            }

            var resources = Component(item, "ResourceContainer");
            return new ItemFacts(
                type,
                cells,
                resources?.GetPointer("capacity") is { } capacity ? Scu(capacity) : null,
                resources?.GetReferences("inclusiveResources").Any(r => r?.Name == "ResourceType.InertMaterials") == true);
        }

        // A single as the decimal it was written as, its shortest form, so that 58.8 is 58.8 and not 58.799999237.
        private static double Decimal(float value) => double.Parse(value.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

        // Whole cells along one side, allowing for a single's rounding.
        private static double Cells(float metres) => Math.Floor((metres / CellMetres) + 0.001);

        /// <summary>A capacity in SCU, from whichever of the game's three units it is given in; null for another.</summary>
        private static double? Scu(DataForgeInstance capacity) => capacity.StructName switch
        {
            "SStandardCargoUnit" => Decimal(capacity.GetSingle("standardCargoUnits")),
            "SCentiCargoUnit" => capacity.GetInt32("centiSCU") / 100.0,
            "SMicroCargoUnit" => capacity.GetInt32("microSCU") / 1_000_000.0,
            _ => null,
        };

        /// <param name="path">The records whose loadouts lead here, so that a loadout that names an item on its own path is not followed again.</param>
        private void Walk(DataForgeInstance? loadout, List<DataForgeRecord> items, HashSet<Guid> path)
        {
            if (loadout is null || path.Count > DeepestLoadout)
            {
                return;
            }

            if (loadout.StructName != ManualLoadout)
            {
                if (loadout.StructName == FileLoadout)
                {
                    Encrypted++;
                }

                return;
            }

            foreach (var entry in loadout.GetClasses("entries"))
            {
                if (Item(entry) is not { } item)
                {
                    continue;
                }

                items.Add(item);
                if (path.Add(item.Id))
                {
                    Walk(entry.GetPointer("loadout") ?? DefaultLoadout(item), items, path);
                    path.Remove(item.Id);
                }
            }
        }

        /// <summary>
        /// The record an entry names by reference, or else by class, or null for an empty port or a record the database
        /// lacks either way, which is counted.
        /// </summary>
        private DataForgeRecord? Item(DataForgeInstance entry)
        {
            var id = entry.GetReferenceId("entityClassReference");
            var name = entry.GetString("entityClassName");
            if (id == Guid.Empty && name.Length == 0)
            {
                return null;
            }

            return Found((id == Guid.Empty ? null : records.Find(id)) ?? (name.Length == 0 ? null : byClass.GetValueOrDefault(name)));
        }

        private DataForgeRecord? Found(DataForgeRecord? record)
        {
            if (record is null)
            {
                Missing++;
            }

            return record;
        }
    }
}
