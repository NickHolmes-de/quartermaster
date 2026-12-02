namespace Quartermaster.Places;

/// <summary>
/// The queries on a store of places (docs/locations.md "Answering From the Store"): finding a place by name, a
/// place's description, the place an entity name stands for, and the nearest places with a service. It reads only
/// the store it is given.
/// </summary>
public sealed class PlaceIndex
{

    private readonly Dictionary<string, Place> _byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Place> _byEntity = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<NamedPlace> _names = [];

    /// <summary>Each place's chain of parents, system and body, by its key, worked out once when the index is built.</summary>
    private readonly Dictionary<string, Lineage> _lineage = new(StringComparer.Ordinal);

    public PlaceIndex(PlaceStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        Store = store;
        foreach (var place in store.Places)
        {
            if (!_byKey.TryAdd(place.Key, place))
            {
                continue;
            }

            _names.Add(NamedPlace.Of(place));
            foreach (var entity in place.EntityNames)
            {
                _byEntity.TryAdd(entity, place);
            }
        }

        foreach (var place in _byKey.Values)
        {
            _lineage.Add(place.Key, Trace(place));
        }
    }

    /// <summary>
    /// The store the queries read.
    /// </summary>
    public PlaceStore Store { get; }

    /// <summary>
    /// The place with the key <paramref name="key"/>, or null.
    /// </summary>
    public Place? Get(string? key) => key is null ? null : _byKey.GetValueOrDefault(key);

    /// <summary>
    /// The places whose names match what the player said, the closest first; none when nothing is close enough, or
    /// the name is longer than <see cref="Text.GameText.LongestName"/> characters (docs/locations.md "Finding a Place
    /// by Name"). The allow-list caps how many are sent.
    /// </summary>
    public IReadOnlyList<Place> Find(string said) => PlaceNames.Match(_names, said);

    /// <summary>
    /// The place the entity name <paramref name="entityName"/> stands for, such as a quantum jump's destination;
    /// null for one the store doesn't know, such as a mission beacon (docs/locations.md "Where the Player Is").
    /// </summary>
    public Place? ForEntity(string? entityName) => entityName is null ? null : _byEntity.GetValueOrDefault(entityName);

    /// <summary>
    /// The places named exactly <paramref name="name"/>, once both are normalised, that are no system or star, the ones
    /// the starmap shows first; never by the fuzzy steps of <see cref="Find"/>, since the name is the game's own.
    /// </summary>
    public IReadOnlyList<Place> Named(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var wanted = PlaceNames.Normalise(name);
        return [.. _names
            .Where(n => n.Normalised.Length > 0 && n.Normalised == wanted && n.Place.Kind is not (PlaceKind.System or PlaceKind.Star))
            .Select(n => n.Place)
            .OrderBy(p => p.Shown ? 0 : 1)
            .ThenBy(p => p.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Where the player is (docs/locations.md "Where the Player Is"), from the names the current trip keeps: a route's
    /// <paramref name="start"/>, which is newer than the stop whenever it is set and then decides alone, else the
    /// <paramref name="stop"/>, an entity name. A start is found by <see cref="Named"/>; one shared by places in several
    /// systems is the one in the system of the <paramref name="target"/>, else of the stop. Null when the start names no
    /// place, or no one place, or neither name is set.
    /// </summary>
    public Place? PlayerAt(string? start, string? stop, string? target)
    {
        if (start is null)
        {
            return ForEntity(stop);
        }

        var named = Named(start);
        if (named.Count <= 1)
        {
            return named.Count == 1 ? named[0] : null;
        }

        var system = SystemBy(target) ?? SystemBy(stop);
        return system is null ? null : named.FirstOrDefault(p => SystemOf(p) == system);
    }

    /// <summary>The system of the place an entity name stands for; null when the store doesn't know it or it has none.</summary>
    private Place? SystemBy(string? entityName) => ForEntity(entityName) is { } place ? SystemOf(place) : null;

    /// <summary>
    /// What <paramref name="place"/> is: its kind, what it is on or at, its system, and its services.
    /// </summary>
    public PlaceDescription Describe(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);
        var system = SystemOf(place);
        var parent = Get(place.Parent);
        var on = parent is null || parent == system ? null : parent;
        return new PlaceDescription(place, on, system, [.. place.Services.Where(Services.IsKnown)]);
    }

    /// <summary>
    /// The places nearest <paramref name="from"/> that offer <paramref name="service"/>, the closest first, by straight-line
    /// distance within its system (docs/locations.md "Nearest With a Service"). None when the service is not one of
    /// the table's keys, <paramref name="from"/> has no position or system, or no place in its system offers it.
    /// </summary>
    public IReadOnlyList<NearbyPlace> Nearest(Place from, string service) => Nearest(from, [service], kind: null);

    /// <summary>
    /// The places nearest <paramref name="from"/> of the kind <paramref name="kind"/>, when given, that offer every one of
    /// <paramref name="services"/>, the closest first, by straight-line distance within its system (docs/locations.md
    /// "Nearest With a Service"). None when neither a service nor a kind is given, a service is not one of the table's
    /// keys, <paramref name="from"/> has no position or system, or no place in its system matches.
    /// </summary>
    public IReadOnlyList<NearbyPlace> Nearest(Place from, IReadOnlyCollection<string> services, PlaceKind? kind)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(services);
        if ((services.Count == 0 && kind is null) || !AllKnown(services) || from.Position is not { } origin || SystemOf(from) is not { } system)
        {
            return [];
        }

        return [.. _byKey.Values
            .Where(place => place != from && place.Position is not null && Matches(place, services, kind) && SystemOf(place) == system)
            .Select(place => (Place: place, Metres: origin.DistanceTo(place.Position!.Value)))
            .OrderBy(nearby => nearby.Metres)
            .ThenBy(nearby => nearby.Place.Key, StringComparer.Ordinal)
            .Select(nearby => Between(from, nearby.Place)!)];
    }

    /// <summary>
    /// Whether <paramref name="place"/> is of the kind <paramref name="kind"/>, when given, and offers every one of
    /// <paramref name="services"/>.
    /// </summary>
    public static bool Matches(Place place, IReadOnlyCollection<string> services, PlaceKind? kind)
    {
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(services);
        if (kind is not null && place.Kind != kind)
        {
            return false;
        }

        foreach (var service in services)
        {
            if (!Offers(place, service))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="place"/> offers <paramref name="service"/>, by its key.</summary>
    private static bool Offers(Place place, string service)
    {
        var offered = place.Services;
        for (var i = 0; i < offered.Count; i++)
        {
            if (string.Equals(offered[i], service, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool AllKnown(IReadOnlyCollection<string> services)
    {
        foreach (var service in services)
        {
            if (!Services.IsKnown(service))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// <paramref name="to"/> as seen from <paramref name="from"/>: what it is, and its straight-line distance, or the
    /// planet or moon both are on or around instead (docs/locations.md "Distances"). Null when either has no position,
    /// or they are not in the same system, since a distance across a jump point means nothing.
    /// </summary>
    public NearbyPlace? Between(Place from, Place to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from.Position is not { } origin || to.Position is not { } target || SystemOf(from) is not { } system || SystemOf(to) != system)
        {
            return null;
        }

        var metres = origin.DistanceTo(target);
        var fromBody = BodyOf(from);
        var sharedBody = fromBody is not null && BodyOf(to) == fromBody ? fromBody : null;
        return new NearbyPlace(Describe(to), sharedBody is null ? new Away(metres) : new AlsoAt(sharedBody));
    }

    /// <summary>
    /// <paramref name="place"/> and every place whose parents include it, at any depth, so that an outpost on a moon of
    /// a planet is the planet's too (docs/locations.md "What Is On or Around a Place").
    /// </summary>
    public IEnumerable<Place> Within(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return _byKey.Values.Where(p => InChain(p, place));
    }

    /// <summary>
    /// The places the starmap shows whose parents include <paramref name="body"/>, at any depth, not it itself, of the
    /// kind <paramref name="kind"/> and offering <paramref name="service"/> when given, ordered by kind, a place of no
    /// known kind last, and then name (docs/locations.md "What Is On or Around a Place").
    /// </summary>
    public IReadOnlyList<Place> Under(Place body, PlaceKind? kind, string? service)
    {
        ArgumentNullException.ThrowIfNull(body);
        return [.. _byKey.Values
            .Where(p => p != body && p.Shown && InChain(p, body) && (kind is null || p.Kind == kind) && (service is null || Offers(p, service)))
            .OrderBy(p => p.Kind == PlaceKind.Place ? int.MaxValue : (int)p.Kind)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The system <paramref name="place"/> is in:the nearest of it and its parents that is a system, else the
    /// nearest that is a star; null when neither is among them.
    /// </summary>
    public Place? SystemOf(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return LineageOf(place).System;
    }

    /// <summary>
    /// The planet or moon <paramref name="place"/> is on or around: the nearest of it and its parents that is one.
    /// A place on a body's surface turns with it, so that a distance between two places around one body means
    /// little (docs/locations.md "Distances").
    /// </summary>
    public Place? BodyOf(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return LineageOf(place).Body;
    }

    /// <summary>Whether <paramref name="ancestor"/> is <paramref name="place"/> or one of its parents, at any depth.</summary>
    private bool InChain(Place place, Place ancestor)
    {
        foreach (var link in LineageOf(place).Chain)
        {
            if (link == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The place's lineage as the index worked it out; for a place the index holds not, such as an equal copy, worked
    /// out now, so that the chain starts with the place given.
    /// </summary>
    private Lineage LineageOf(Place place) =>
        _lineage.TryGetValue(place.Key, out var lineage) && ReferenceEquals(lineage.Chain[0], place) ? lineage : Trace(place);

    /// <summary>
    /// The place and its parents, nearest first, stopping at a parent the store lacks or a cycle; its system, the nearest
    /// that is a system, else the nearest that is a star; and its body, the nearest planet or moon.
    /// </summary>
    private Lineage Trace(Place place)
    {
        var chain = new List<Place>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = place; current is not null && seen.Add(current.Key); current = Get(current.Parent))
        {
            chain.Add(current);
        }

        Place? system = null;
        Place? star = null;
        Place? body = null;
        foreach (var link in chain)
        {
            system ??= link.Kind == PlaceKind.System ? link : null;
            star ??= link.Kind == PlaceKind.Star ? link : null;
            body ??= link.Kind is PlaceKind.Planet or PlaceKind.Moon ? link : null;
        }

        return new Lineage([.. chain], system ?? star, body);
    }

    /// <summary>A place's chain of parents, nearest first and starting with the place, its system and its body.</summary>
    private sealed record Lineage(Place[] Chain, Place? System, Place? Body);
}

/// <summary>
/// What a place is: its kind, what it is on or at (its parent, unless that is its system), its system, and the
/// services it offers by the table's keys.
/// </summary>
public sealed record PlaceDescription(Place Place, Place? On, Place? System, IReadOnlyList<string> Services);

/// <summary>
/// A place as seen from another: what it is, and how far it is (docs/locations.md "Distances").
/// </summary>
public sealed record NearbyPlace(PlaceDescription Description, Proximity Proximity);

/// <summary>The place is <paramref name="Metres"/> away in a straight line, and on or around no body the other shares.</summary>
public sealed record Away(double Metres);

/// <summary>Both places are on or around <paramref name="Body"/>, so no distance is given, since it turns with the body.</summary>
public sealed record AlsoAt(Place Body);

/// <summary>How far a place is from another: a distance, or the body both are on or around instead.</summary>
public union Proximity(Away, AlsoAt);
