using Quartermaster.Places;

namespace Quartermaster.Tests.Places;

/// <summary>
/// A made-up store of places in two made-up systems, with no data from the game (DEV-7).
/// </summary>
internal static class TestPlaces
{
    public static PlaceStore Store() => new(
        PlaceStore.CurrentFormat,
        "LIVE",
        "sc-alpha-9.9.0",
        "9.9.1.12345",
        "1234567",
        new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero),
        [
            P("Ostrin", "Ostrin", PlaceKind.System, null, At(0, 0, 0)),
            P("OstrinStar", "Ostrin", PlaceKind.Star, "Ostrin", At(0, 0, 0)),
            P("Kesh", "Ostrin II", PlaceKind.Planet, "OstrinStar", At(1e10, 0, 0)),
            P("Varra", "Varra", PlaceKind.Moon, "Kesh", At(1e10 + 2e8, 0, 0)),
            P("Lowport", "Lowport", PlaceKind.City, "Kesh", At(1e10, 4e5, 0), [Services.VehicleServices, Services.Medical], ["lowport_all-001"]),
            P("KeshGateway", "Kesh Gateway", PlaceKind.Station, "Kesh", At(1e10, 0, 5e5), [Services.VehicleServices, Services.Docking], ["OOC_Kesh_Gateway"]),
            P("MillersRest", "Miller’s Rest", PlaceKind.Outpost, "Varra", At(1e10 + 2e8, 1e5, 0), [Services.LandingPad, "Buy Hats"], ["Outpost_Varra_Millers"]),
            P("HaldenPoint", "Halden Point", PlaceKind.Station, "OstrinStar", At(1e10 + 7.8e5, 0, 0), [Services.VehicleServices], ["halden_point"]),
            P("FarYard", "Far Yard", PlaceKind.Station, "OstrinStar", At(5e10, 0, 0), [Services.VehicleServices]),
            P("Unplaced", "Quiet Rest", PlaceKind.Outpost, "Varra", null, [Services.VehicleServices]),
            P("CorvidGatewayOstrin", "Corvid Gateway", PlaceKind.Station, "OstrinStar", At(3e10, 0, 0), [Services.VehicleServices]),
            P("Tarn", "Tarn", PlaceKind.System, null, At(0, 0, 0)),
            P("TarnStar", "Tarn", PlaceKind.Star, "Tarn", At(0, 0, 0)),
            P("CorvidGatewayTarn", "Corvid Gateway", PlaceKind.Station, "TarnStar", At(1e10, 1, 0), [Services.VehicleServices], ["corvid_gateway_tarn"]),
            P("Hidden", "Back Rest", PlaceKind.Outpost, "Varra", At(1e10 + 2e8, 0, 1e5), shown: false),
        ]);

    public static PlaceIndex Index() => new(Store());

    private static Position At(double x, double y, double z) => new(x, y, z);

    private static Place P(
        string key,
        string name,
        PlaceKind kind,
        string? parent,
        Position? position,
        string[]? services = null,
        string[]? entities = null,
        bool shown = true) =>
        new(key, name, kind, parent, shown, position, services ?? [], entities ?? []);
}
