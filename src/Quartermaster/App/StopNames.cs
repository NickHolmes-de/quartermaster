using Quartermaster.Places;
using Quartermaster.Store.Sqlite;

namespace Quartermaster.App;

/// <summary>
/// A stop's name as it is shown: the name of the place it stands for in the store of places, or the name as the ledger
/// keeps it when no store knows it, or there is none (docs/locations.md "Stops Named by the Store"). A jump's name is
/// found through the store's entity names, a route's start by the exact normalised name. The ledger keeps the raw name
/// (DATA-10); only what is shown or sent is mapped.
/// </summary>
internal static class StopNames
{
    /// <summary>The name of the first store's place that <paramref name="stop"/> stands for, else <paramref name="stop"/>.</summary>
    public static string Of(string stop, params ReadOnlySpan<PlaceIndex> stores) => Find(stop, stores)?.Name ?? stop;

    /// <inheritdoc cref="Of(string, ReadOnlySpan{PlaceIndex})"/>
    public static string Of(string stop, IReadOnlyList<PlaceIndex> stores) => Find(stop, stores)?.Name ?? stop;

    /// <summary>
    /// A stop's key, which the legs' routes are worked out on (docs/ledger-legs.md "Routes"): the key of the first store's
    /// place that <paramref name="stop"/> stands for, else <paramref name="stop"/>, so that two names of one place are
    /// one stop.
    /// </summary>
    public static string KeyOf(string stop, params ReadOnlySpan<PlaceIndex> stores) => Find(stop, stores)?.Key ?? stop;

    /// <inheritdoc cref="KeyOf(string, ReadOnlySpan{PlaceIndex})"/>
    public static string KeyOf(string stop, IReadOnlyList<PlaceIndex> stores) => Find(stop, stores)?.Key ?? stop;

    /// <summary>Gives stops' keys through <paramref name="stores"/>, in that order.</summary>
    public static Func<string, string> KeysThrough(IReadOnlyList<PlaceIndex> stores) => stop => KeyOf(stop, stores);

    /// <summary>Gives stops' keys through the store <paramref name="index"/> gives at each call, or the raw names while it gives none.</summary>
    public static Func<string, string> KeysThrough(Func<PlaceIndex?> index) => stop => index() is { } store ? KeyOf(stop, store) : stop;

    /// <summary>Names stops through <paramref name="stores"/>, in that order.</summary>
    public static Func<string, string> Through(IReadOnlyList<PlaceIndex> stores) => stop => Of(stop, stores);

    /// <summary>Names stops through the store <paramref name="index"/> gives at each call, or as they are while it gives none.</summary>
    public static Func<string, string> Through(Func<PlaceIndex?> index) => stop => index() is { } store ? Of(stop, store) : stop;

    /// <summary>
    /// Whether a route's <paramref name="start"/>, with the <paramref name="target"/> set from it, names a stop
    /// (docs/ledger-legs.md "A Stop's Name"): the store finds it as the player's place is found, and it is a city, a station
    /// or an outpost. False with no store.
    /// </summary>
    public static bool NamesStop(string start, string? target, PlaceIndex store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store.PlayerAt(start, stop: null, target) is { Kind: PlaceKind.City or PlaceKind.Station or PlaceKind.Outpost };
    }

    /// <summary>Whether a start names a stop, by the first of <paramref name="stores"/> that finds it as a place.</summary>
    public static Func<string, string?, bool> StartsThrough(IReadOnlyList<PlaceIndex> stores) => (start, target) =>
    {
        foreach (var store in stores)
        {
            if (store.PlayerAt(start, stop: null, target) is not null)
            {
                return NamesStop(start, target, store);
            }
        }

        return false;
    };

    /// <summary>Whether a start names a stop, through the store <paramref name="index"/> gives at each call; none while it gives none.</summary>
    public static Func<string, string?, bool> StartsThrough(Func<PlaceIndex?> index) =>
        (start, target) => index() is { } store && NamesStop(start, target, store);

    /// <summary>
    /// The place a stop's name stands for in <paramref name="store"/>: by its entity names, else, for a route's start, the
    /// one place of that exact name; null for none, or for a name several places share.
    /// </summary>
    public static Place? PlaceOf(string stop, PlaceIndex store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return store.ForEntity(stop) ?? (store.Named(stop) is [var one] ? one : null);
    }

    private static Place? Find(string stop, PlaceIndex store) => PlaceOf(stop, store);

    /// <summary>The first store's place that <paramref name="stop"/> stands for; null for none.</summary>
    private static Place? Find(string stop, ReadOnlySpan<PlaceIndex> stores)
    {
        ArgumentNullException.ThrowIfNull(stop);
        foreach (var store in stores)
        {
            if (Find(stop, store) is { } place)
            {
                return place;
            }
        }

        return null;
    }

    private static Place? Find(string stop, IReadOnlyList<PlaceIndex> stores)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(stores);
        for (var i = 0; i < stores.Count; i++)
        {
            if (Find(stop, stores[i]) is { } place)
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>
    /// The store of places of every universe's file in the app's folder that can be read, LIVE's first and then by
    /// channel, each read once on a connection of its own and closed, so that the report, which reads a ledger of every
    /// channel, names a stop through the file most likely to know it. A file that is missing, refused or unreadable is
    /// left out, and with no SQLite every file is.
    /// </summary>
    public static IReadOnlyList<PlaceIndex> Stores(string appFolder)
    {
        var stores = new List<PlaceIndex>();
        foreach (var file in UniverseFile.Paths(appFolder))
        {
            try
            {
                stores.Add(new PlaceIndex(UniverseFile.Read(file)));
            }
            catch (SqliteLoadException)
            {
                // No SQLite: no file can be read, and every stop is shown as the ledger keeps it.
                break;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or SqliteException)
            {
                // A file that can't be read names nothing; its stops are shown as the ledger keeps them.
            }
        }

        return stores;
    }
}
