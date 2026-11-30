namespace Quartermaster.Places;

/// <summary>
/// The services a place offers, by their keys, and the game's amenities each stands for (docs/locations.md
/// "What Is Kept"). An amenity the table lacks is kept by its own name, and offered by no tool.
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

    private static readonly Dictionary<string, string[]> ByAmenity = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Vehicle Services"] = [VehicleServices],
        ["Docking"] = [Docking],
        ["Hospital"] = [Medical],
        ["Clinic"] = [Medical],
        ["Refinery"] = [Refinery],
        ["Commodity Trading - Freight Elevator"] = [Cargo],
        ["Commodity Trading - Loading Dock"] = [Cargo],
        ["Buy Weapons"] = [Weapons],
        ["Buy Ship Items and Weapons"] = [ShipItems],
        ["Buy Armor"] = [Armour],
        ["Buy Clothing"] = [Clothing],
        ["Buy Vehicles"] = [BuyShip],
        ["Rent Vehicles"] = [RentShip],
        ["Buy and Rent Vehicles"] = [BuyShip, RentShip],
        ["Hangar S"] = [Hangar],
        ["Hangar M"] = [Hangar],
        ["Hangar L"] = [Hangar],
        ["Hangar XL"] = [Hangar],
        ["Landing Pad S"] = [LandingPad],
        ["Landing Pad M"] = [LandingPad],
        ["Landing Pad L"] = [LandingPad],
        ["Landing Pad XL"] = [LandingPad],
        ["Garage"] = [Garage],
        ["Food Court"] = [Food],
    };

    /// <summary>
    /// Every service's key.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
        [VehicleServices, Docking, Medical, Refinery, Cargo, Weapons, ShipItems, Armour, Clothing, BuyShip, RentShip, Hangar, LandingPad, Garage, Food];

    /// <summary>
    /// The services the game's amenity <paramref name="amenity"/> stands for, or none when the table lacks it.
    /// </summary>
    public static IReadOnlyList<string> ForAmenity(string amenity) => ByAmenity.GetValueOrDefault(amenity) ?? [];

    /// <summary>
    /// Whether <paramref name="service"/> is one of the table's keys.
    /// </summary>
    public static bool IsKnown(string service) => All.Contains(service, StringComparer.Ordinal);
}
