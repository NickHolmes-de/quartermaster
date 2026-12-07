namespace Quartermaster.Places;

/// <summary>
/// The services a place offers, by their keys (docs/locations.md "What Is Kept"). The game's amenities each stands
/// for are the extraction's table, <c>PlacesExtraction</c>'s, so that the store's project holds nothing of the archive.
/// </summary>
public static class Services
{
    public const string VehicleServices = "vehicle_services";
    public const string Docking = "docking";
    public const string Medical = "medical";
    public const string Refinery = "refinery";
    public const string Cargo = "cargo";
    public const string Weapons = "weapons";
    public const string ShipItems = "ship_items";
    public const string Armour = "armour";
    public const string Clothing = "clothing";
    public const string BuyShip = "buy_ship";
    public const string RentShip = "rent_ship";
    public const string Hangar = "hangar";
    public const string LandingPad = "landing_pad";
    public const string Garage = "garage";
    public const string Food = "food";

    /// <summary>
    /// Every service's key.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
        [VehicleServices, Docking, Medical, Refinery, Cargo, Weapons, ShipItems, Armour, Clothing, BuyShip, RentShip, Hangar, LandingPad, Garage, Food];

    /// <summary>
    /// Whether <paramref name="service"/> is one of the table's keys.
    /// </summary>
    public static bool IsKnown(string service) => Known.Contains(service);

    private static readonly HashSet<string> Known = new(All, StringComparer.Ordinal);
}
