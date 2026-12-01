using System.Text.RegularExpressions;
using Quartermaster.Game;
using Quartermaster.GameData.Archive;
using Quartermaster.GameData.DataForge;
using Quartermaster.Places;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Builds a channel's store of places from its own <c>Data.p4k</c> (ADR 0018, docs/locations.md "The Extraction"):
/// the starmap's records and the amenity types from the DataForge database, the names from <c>global.ini</c>, and
/// the positions and entity names from the systems' object containers. It only reads the game's folder.
/// </summary>
public static partial class PlacesExtraction
{
    /// <summary>
    /// The DataForge database's path in the archive.
    /// </summary>
    internal const string DatabaseEntry = @"Data\Game2.dcb";

    /// <summary>
    /// The English text's path in the archive.
    /// </summary>
    internal const string TextEntry = @"Data\Localization\english\global.ini";

    private const string ContainersFolder = @"data\objectcontainers\pu\";

    private static readonly Dictionary<string, PlaceKind> Kinds = new(StringComparer.Ordinal)
    {
        ["SolarSystem"] = PlaceKind.System,
        ["Star"] = PlaceKind.Star,
        ["Planet"] = PlaceKind.Planet,
        ["Moon"] = PlaceKind.Moon,
        ["LandingZone"] = PlaceKind.City,
        ["Manmade"] = PlaceKind.Station,
        ["Manmade_VisibleOnInteraction"] = PlaceKind.Station,
        ["Outpost"] = PlaceKind.Outpost,
        ["Outpost_InvalidQT"] = PlaceKind.Outpost,
        ["Asteroid"] = PlaceKind.Asteroid,
        ["Asteroid_ValidQT"] = PlaceKind.Asteroid,
        ["JumpPoint"] = PlaceKind.JumpPoint,
        ["ManmadeJumpPoint"] = PlaceKind.JumpPoint,
        ["PointOfInterest"] = PlaceKind.PointOfInterest,
    };

    // The services each of the game's amenities stands for (docs/locations.md "What Is Kept"). An amenity the table
    // lacks is kept by its own name, and offered by no tool.
    private static readonly Dictionary<string, string[]> Amenities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Vehicle Services"] = [Services.VehicleServices],
        ["Docking"] = [Services.Docking],
        ["Hospital"] = [Services.Medical],
        ["Clinic"] = [Services.Medical],
        ["Refinery"] = [Services.Refinery],
        ["Commodity Trading - Freight Elevator"] = [Services.Cargo],
        ["Commodity Trading - Loading Dock"] = [Services.Cargo],
        ["Buy Weapons"] = [Services.Weapons],
        ["Buy Ship Items and Weapons"] = [Services.ShipItems],
        ["Buy Armor"] = [Services.Armour],
        ["Buy Clothing"] = [Services.Clothing],
        ["Buy Vehicles"] = [Services.BuyShip],
        ["Rent Vehicles"] = [Services.RentShip],
        ["Buy and Rent Vehicles"] = [Services.BuyShip, Services.RentShip],
        ["Hangar S"] = [Services.Hangar],
        ["Hangar M"] = [Services.Hangar],
        ["Hangar L"] = [Services.Hangar],
        ["Hangar XL"] = [Services.Hangar],
        ["Landing Pad S"] = [Services.LandingPad],
        ["Landing Pad M"] = [Services.LandingPad],
        ["Landing Pad L"] = [Services.LandingPad],
        ["Landing Pad XL"] = [Services.LandingPad],
        ["Garage"] = [Services.Garage],
        ["Food Court"] = [Services.Food],
    };

    /// <summary>
    /// The services the game's amenity <paramref name="amenity"/> stands for, or none when the table lacks it.
    /// </summary>
    internal static IReadOnlyList<string> ForAmenity(string amenity) => Amenities.GetValueOrDefault(amenity) ?? [];

    /// <summary>
    /// The store for the channel <paramref name="install"/> names, built at <paramref name="builtAt"/>.
    /// </summary>
    /// <exception cref="FileNotFoundException">The folder holds no <c>build_manifest.id</c>.</exception>
    /// <exception cref="InvalidDataException">The archive lacks the database or the text, or one of them can't be read.</exception>
    public static PlacesResult Run(GameInstall install, DateTimeOffset builtAt)
    {
        ArgumentNullException.ThrowIfNull(install);
        var manifest = BuildManifest.Read(install.Folder);
        using var archive = P4kArchive.Open(Path.Combine(install.Folder, P4kArchive.FileName));

        // One pass over the directory finds the database, the text and every container of the systems.
        P4kEntry? database = null;
        P4kEntry? text = null;
        var containers = new Dictionary<string, P4kEntry>(StringComparer.Ordinal);
        foreach (var entry in archive.ReadDirectory(IsWanted))
        {
            if (entry.Name.Equals(DatabaseEntry, StringComparison.OrdinalIgnoreCase))
            {
                database = entry;
            }
            else if (entry.Name.Equals(TextEntry, StringComparison.OrdinalIgnoreCase))
            {
                text = entry;
            }
            else if (entry.Name.EndsWith(".socpak", StringComparison.OrdinalIgnoreCase) && entry.Name.StartsWith(ContainersFolder, StringComparison.OrdinalIgnoreCase))
            {
                containers.TryAdd(entry.Name.ToLowerInvariant(), entry);
            }
        }

        var records = DataForgeDatabase.Read(archive.Read(database ?? throw new InvalidDataException($"The archive holds no {DatabaseEntry}")));
        var names = GlobalIni.Parse(archive.Read(text ?? throw new InvalidDataException($"The archive holds no {TextEntry}")));

        var walker = new ObjectContainers(archive, containers);
        foreach (var system in containers.Keys.Where(key => SystemContainer().IsMatch(key)).Order(StringComparer.Ordinal))
        {
            walker.WalkSystem(system);
        }

        return Build(records, names, walker, install.Channel, manifest, builtAt);
    }

    /// <summary>
    /// The places of the starmap's records, keeping each whose parents lead to a star and whose name the text holds
    /// (docs/locations.md "What Is Kept").
    /// </summary>
    internal static PlacesResult Build(DataForgeDatabase records, GlobalIni names, ObjectContainers walker, string channel, BuildManifest manifest, DateTimeOffset builtAt)
    {
        var starMap = records.RecordsOf("StarMapObject");
        var unknownKinds = new SortedSet<string>(StringComparer.Ordinal);
        var unknownServices = new SortedSet<string>(StringComparer.Ordinal);
        var places = new List<Place>();
        var descriptions = new List<string?>();
        foreach (var record in starMap)
        {
            var instance = record.Instance;
            if (!LeadsToAStar(record) || names.Resolve(instance.GetString("name")) is not { } name)
            {
                continue;
            }

            var typeName = instance.GetReference("type")?.Instance.GetString("name") ?? string.Empty;
            if (!Kinds.TryGetValue(typeName, out var kind))
            {
                kind = PlaceKind.Place;
                unknownKinds.Add(typeName);
            }

            var services = new List<string>();
            foreach (var amenity in instance.GetReferences("amenities"))
            {
                if (amenity?.Instance.GetString("name") is not { Length: > 0 } amenityName)
                {
                    continue;
                }

                var known = ForAmenity(amenityName);
                if (known.Count == 0)
                {
                    unknownServices.Add(amenityName);
                    known = [amenityName];
                }

                services.AddRange(known.Where(service => !services.Contains(service, StringComparer.Ordinal)));
            }

            places.Add(new Place(
                record.Name,
                name,
                kind,
                instance.GetReference("parent")?.Name,
                !instance.GetBoolean("hideInStarmap"),
                walker.Positions.TryGetValue(record.Id, out var position) ? position : null,
                services,
                walker.Entities.TryGetValue(record.Id, out var entities) ? entities : []));
            descriptions.Add(instance.HasField("description") ? names.Resolve(instance.GetString("description")) : null);
        }

        // A description is kept only when it is the place's own: a text fewer than 3 places share.
        var kept = PlaceDescriptions.Keep(descriptions);
        for (var i = 0; i < places.Count; i++)
        {
            places[i] = places[i] with { Description = kept[i] };
        }

        var store = new PlaceStore(PlaceStore.CurrentFormat, channel, manifest.Branch, manifest.Version, manifest.Build, builtAt, places);
        return new PlacesResult(store, walker.Opened, [.. unknownKinds], [.. unknownServices]);
    }

    /// <summary>Whether <see cref="Run"/> wants a directory entry: the database, the text or a container of the systems.</summary>
    private static bool IsWanted(ReadOnlySpan<char> name) =>
        name.Equals(DatabaseEntry, StringComparison.OrdinalIgnoreCase)
        || name.Equals(TextEntry, StringComparison.OrdinalIgnoreCase)
        || (name.EndsWith(".socpak", StringComparison.OrdinalIgnoreCase) && name.StartsWith(ContainersFolder, StringComparison.OrdinalIgnoreCase));

    private static bool LeadsToAStar(DataForgeRecord record)
    {
        var seen = new HashSet<Guid>();
        for (DataForgeRecord? current = record; current is not null && seen.Add(current.Id); current = current.Instance.GetReference("parent"))
        {
            if (current.Instance.GetReference("type")?.Instance.StringIs("name", "Star"u8) == true)
            {
                return true;
            }
        }

        return false;
    }

    // A system's own container: data\objectcontainers\pu\system\<system>\<system>system.socpak.
    [GeneratedRegex(@"^data\\objectcontainers\\pu\\system\\([^\\]+)\\\1system\.socpak$", RegexOptions.CultureInvariant)]
    private static partial Regex SystemContainer();
}

/// <summary>
/// What an extraction built: the store, the containers it opened, and the game's types and amenities the tables
/// lack, so that a patch that adds one shows.
/// </summary>
public sealed record PlacesResult(PlaceStore Store, int ContainersOpened, IReadOnlyList<string> UnknownKinds, IReadOnlyList<string> UnknownServices);
