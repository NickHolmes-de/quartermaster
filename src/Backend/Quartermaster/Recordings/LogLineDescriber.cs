using System.Globalization;
using Quartermaster.Game.GameLog;

namespace Quartermaster.Recordings;

/// <summary>
/// Says what a <c>Game.log</c> line of a known kind says, in the line's own wording where that holds no value
/// and with a placeholder for every identifier, name, address and free-text value (docs/game-log.md "Personal
/// Data"). A line whose values can't be found is described by its kind alone, so that nothing of it leaks. The line
/// is read as a span, so that only the description is a string.
/// </summary>
internal static class LogLineDescriber
{
    public static string Describe(GameLogEvent parsed, ReadOnlySpan<char> line, Placeholders placeholders) => parsed.Kind switch
    {
        GameLogKind.LoadingScreenOpened => "loading screen opened",
        GameLogKind.MenuReady => $"main menu ready{Seconds(line)}",
        GameLogKind.InGame => $"in the universe{Place(line, placeholders)}{Seconds(line)}",
        GameLogKind.JoinedServer => $"joined a server{Join(line, placeholders)}",
        GameLogKind.LeftServer => "left the server",
        GameLogKind.ArmisticeEntered => "entered an armistice zone",
        GameLogKind.ArmisticeLeft => "left an armistice zone",
        GameLogKind.MonitoredSpaceEntered => "entered monitored space",
        GameLogKind.MonitoredSpaceLeft => "left monitored space",
        GameLogKind.ShipCalled => $"ship called{Called(line, placeholders)}",
        GameLogKind.QuantumTargeted => $"quantum target set{Ship(line, placeholders)}{Destination(line, placeholders)}",
        GameLogKind.QuantumArrived => $"quantum drive arrived{Ship(line, placeholders)}",
        GameLogKind.PlayerUnbound => "player unbound",
        GameLogKind.ClientSpawned => "client spawned",
        GameLogKind.BuildNamed => "build named",
        GameLogKind.Quit => "game quit",
        GameLogKind.JurisdictionEntered => "entered a jurisdiction",
        GameLogKind.PlayerDied => "player died",
        GameLogKind.RouteCalculated => $"route calculated{Ship(line, placeholders)}{Start(line, placeholders)}",
        GameLogKind.ContractAccepted or GameLogKind.ContractEnded or GameLogKind.ObjectiveMarked => Contract(parsed, placeholders),
        GameLogKind.Purchased or GameLogKind.BlueprintReceived => Bought(parsed, placeholders),
        GameLogKind.Claimed => "claim confirmed",
        GameLogKind.ShipLost or GameLogKind.ShipKilled => Destroyed(parsed),
        GameLogKind.CrimeStatRaised => "crime stat raised",
        GameLogKind.Bleeding => "bleeding",
        GameLogKind.Incapacitated => "incapacitated",
        _ => parsed.Kind.ToString(),
    };

    /// <summary>
    /// A ship destroyed that was the player's or the player's kill, from the values the parser read: the class as the
    /// game names it, since a class is a model, as the telemetry's ship class is shown, and the reason, a fixed word of
    /// the game's. Never its owner, driver or killer, which the parser does not give.
    /// </summary>
    private static string Destroyed(GameLogEvent parsed) => parsed switch
    {
        ShipLostLine lost => $"own ship lost{Plain("class", lost.Class)}{Plain("reason", lost.Reason)}",
        ShipKilledLine killed => $"ship destroyed by the player{Plain("class", killed.Class)}{Plain("reason", killed.Reason)}",
        _ => parsed.Kind.ToString(),
    };

    private static string Plain(string label, string? value) => value is null ? "" : $", {label} {value}";

    /// <summary>
    /// A purchase or a blueprint, from the values the parser read, each name as a placeholder. A purchase's quantity and
    /// price are numbers with nothing of the player in them, shown so that a price can be set beside the balance's change.
    /// </summary>
    private static string Bought(GameLogEvent parsed, Placeholders placeholders) => parsed switch
    {
        PurchasedLine purchased =>
            $"purchase confirmed{Value("shop", purchased.Shop, placeholders)}{Value("item", purchased.Item, placeholders)}"
            + (purchased.Quantity is { } quantity ? string.Create(CultureInfo.InvariantCulture, $", quantity {quantity}") : "")
            + (purchased.ClientPrice is { } price ? string.Create(CultureInfo.InvariantCulture, $", client price {price:0.######}") : ""),
        BlueprintReceivedLine blueprint => $"blueprint received{Value("item", blueprint.Item, placeholders)}",
        _ => parsed.Kind.ToString(),
    };

    /// <summary>
    /// A contract line, from the values the parser read, so that a value it dropped gets no placeholder and the summary
    /// pairs the lines as the parser does. The accept's title is never shown.
    /// </summary>
    private static string Contract(GameLogEvent parsed, Placeholders placeholders) => parsed switch
    {
        ContractAcceptedLine accepted => $"contract accepted{Value("contract", accepted.Contract?.ToString(), placeholders)}",
        ContractEndedLine ended => $"contract ended{Value("contract", ended.Contract?.ToString(), placeholders)}{Ending(ended.End)}",
        ObjectiveMarkedLine marked =>
            $"objective marked{Value("contract", marked.Contract?.ToString(), placeholders)}{Value("definition", marked.Definition, placeholders)}"
            + Value("definition-id", marked.DefinitionId?.ToString(), placeholders),
        _ => parsed.Kind.ToString(),
    };

    /// <summary>A value as its placeholder of the kind, labelled by the kind; nothing when the parser kept none.</summary>
    private static string Value(string kind, string? value, Placeholders placeholders) =>
        value is null ? "" : $", {kind.Replace('-', ' ')} {placeholders.For(kind, value)}";

    /// <summary>How a contract ended, as the parser read it: a fixed word, never the line's text.</summary>
    private static string Ending(ContractEnd? end) => end switch
    {
        ContractEnd.Completed => ", completed",
        ContractEnd.Failed => ", failed",
        ContractEnd.Abandoned => ", abandoned",
        ContractEnd.Ended => ", ended",
        _ => "",
    };

    /// <summary>The seconds a loading screen took, a number with no value of the player in it.</summary>
    private static string Seconds(ReadOnlySpan<char> text) =>
        Between(text, " closed after ", " seconds", out var value) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? string.Create(CultureInfo.InvariantCulture, $", loading took {seconds:0.0} s")
            : "";

    private static string Place(ReadOnlySpan<char> text, Placeholders placeholders) =>
        Between(text, "Loading screen for ", " : ", out var place) && place.Length > 0 ? $", spawn {placeholders.For("location", place)}" : "";

    /// <summary>The values a join names: each one's marker in the line, its placeholder's kind, and its label.</summary>
    private static readonly (string Marker, string Kind, string Label)[] JoinValues =
    [
        ("address[", "address", "address"), ("port[", "port", "port"), ("shard[", "shard", "shard"), ("locationId[", "location", "location"),
    ];

    private static string Join(ReadOnlySpan<char> text, Placeholders placeholders)
    {
        var parts = new List<string>();
        foreach (var (marker, kind, label) in JoinValues)
        {
            if (Between(text, marker, "]", out var value))
            {
                parts.Add($"{label} {placeholders.For(kind, value)}");
            }
        }

        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
    }

    private static string Called(ReadOnlySpan<char> text, Placeholders placeholders)
    {
        var parts = new List<string>();
        if (Between(text, "VehicleEntityId: [", "]", out var vehicle))
        {
            parts.Add($"vehicle {placeholders.For("vehicle", vehicle)}");
        }

        var area = text.IndexOf("LandingArea: ", StringComparison.Ordinal);
        if (area >= 0)
        {
            var rest = text[(area + "LandingArea: ".Length)..];
            var owner = rest.IndexOf("'s", StringComparison.Ordinal);
            if (owner > 0)
            {
                parts.Add($"landing area of {placeholders.For("player", rest[..owner])}");
            }
            else if (rest.IndexOf(" [", StringComparison.Ordinal) is var end and > 0)
            {
                parts.Add($"landing area {placeholders.For("location", rest[..end])}");
            }
        }

        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
    }

    private static string Ship(ReadOnlySpan<char> text, Placeholders placeholders)
    {
        var navigation = text.IndexOf("|CSCItemNavigation", StringComparison.Ordinal);
        if (navigation <= 0)
        {
            return "";
        }

        var bar = text[..navigation].LastIndexOf('|');
        var ship = bar < 0 ? [] : text[(bar + 1)..navigation].Trim();
        return ship.Length == 0 ? "" : $", ship {placeholders.For("ship", ship)}";
    }

    private static string Destination(ReadOnlySpan<char> text, Placeholders placeholders) =>
        Between(text, "Player has selected point ", " as their destination", out var point) && point.Length > 0
            ? $", destination {placeholders.For("location", point)}"
            : "";

    private static string Start(ReadOnlySpan<char> text, Placeholders placeholders) =>
        Between(text, "Projected Start Location is ", " for route to destination", out var start) && start.Trim().Length > 0
            ? $", start {placeholders.For("location", start.Trim())}"
            : "";

    /// <summary>Finds the text between two markers; false when either is missing.</summary>
    private static bool Between(ReadOnlySpan<char> text, string start, string end, out ReadOnlySpan<char> value)
    {
        value = [];
        var from = text.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return false;
        }

        from += start.Length;
        var to = text[from..].IndexOf(end, StringComparison.Ordinal);
        if (to < 0)
        {
            return false;
        }

        value = text.Slice(from, to);
        return true;
    }
}
