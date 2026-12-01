using Quartermaster.Places;

namespace Quartermaster.App;

/// <summary>
/// A stop's name as it is shown: the name of the place its entity name stands for in the store of places, or the name
/// as the ledger keeps it when no store knows it, or there is none (docs/locations.md "Stops Named by the Store"). The
/// ledger keeps the raw name (DATA-10); only what is shown or sent is mapped.
/// </summary>
internal static class StopNames
{
    /// <summary>The name of the first store's place that <paramref name="stop"/> stands for, else <paramref name="stop"/>.</summary>
    public static string Of(string stop, params ReadOnlySpan<PlaceIndex> stores) => Find(stop, stores)?.Name ?? stop;

    /// <inheritdoc cref="Of(string, ReadOnlySpan{PlaceIndex})"/>
    public static string Of(string stop, IReadOnlyList<PlaceIndex> stores) => Find(stop, stores)?.Name ?? stop;

    /// <summary>
    /// A stop's key, which the legs' routes are worked out on (docs/ledger.md "Routes"): the key of the first store's
    /// place that <paramref name="stop"/> stands for, else <paramref name="stop"/>, so that two entity names of one place
    /// are one stop.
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

    /// <summary>The first store's place that <paramref name="stop"/> stands for; null for none.</summary>
    private static Place? Find(string stop, ReadOnlySpan<PlaceIndex> stores)
    {
        ArgumentNullException.ThrowIfNull(stop);
        foreach (var store in stores)
        {
            if (store.ForEntity(stop) is { } place)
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
            if (stores[i].ForEntity(stop) is { } place)
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>
    /// Every store of places in the app's folder that can be read, LIVE's first and then by channel, so that the report,
    /// which reads a ledger of every channel, names a stop through the store most likely to know it. A store that is
    /// missing, of another format or unreadable is left out.
    /// </summary>
    public static IReadOnlyList<PlaceIndex> Stores(string appFolder)
    {
        var stores = new List<PlaceIndex>();
        foreach (var file in PlaceStoreFile.Paths(appFolder))
        {
            try
            {
                stores.Add(new PlaceIndex(PlaceStoreFile.Read(file)));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                // A store that can't be read names nothing; its stops are shown as the ledger keeps them.
            }
        }

        return stores;
    }
}
