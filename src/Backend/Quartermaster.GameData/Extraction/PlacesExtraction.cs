using System.Text.RegularExpressions;
using Quartermaster.GameData.Archive;
using Quartermaster.GameData.DataForge;
using Quartermaster.Places;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Builds a channel's store of places from its own <c>Data.p4k</c> (ADR 0018, docs/locations.md "The Extraction"):
/// the starmap's records and the amenity types from the DataForge database, the names from <c>global.ini</c>, and
/// the positions and entity names from the systems' object containers. <see cref="GameDataExtraction"/> opens the
/// archive and runs it.
/// </summary>
public static partial class PlacesExtraction
{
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
    /// The places of the channel <paramref name="archive"/> is from: the systems' containers among
    /// <paramref name="containers"/> walked for positions and entity names, then the starmap's records read.
    /// </summary>
    internal static PlacesResult Run(P4kArchive archive, Dictionary<string, P4kEntry> containers, DataForgeDatabase records, GlobalIni names, string channel, BuildManifest manifest, DateTimeOffset builtAt)
    {
        var walker = new ObjectContainers(archive, containers);
        foreach (var system in containers.Keys.Where(key => SystemContainer().IsMatch(key)).Order(StringComparer.Ordinal))
        {
            walker.WalkSystem(system);
        }

        return Build(records, names, walker, channel, manifest, builtAt);
    }

    /// <summary>Whether <paramref name="name"/> is an object container under the systems' folder, which the places' walk may open.</summary>
    internal static bool IsContainer(ReadOnlySpan<char> name) =>
        name.EndsWith(".socpak", StringComparison.OrdinalIgnoreCase) && name.StartsWith(ContainersFolder, StringComparison.OrdinalIgnoreCase);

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

        var store = new PlaceStore(channel, manifest.Branch, manifest.Version, manifest.Build, builtAt, places);
        return new PlacesResult(store, walker.Opened, [.. unknownKinds], [.. unknownServices], walker.Providers);
    }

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
