using System.Globalization;
using Quartermaster.Game.GameLog;

namespace Quartermaster.Ledger.Recordings;

/// <summary>
/// Says what a <c>Game.log</c> line of a known kind says, in the line's own wording where that holds no value
/// and with a placeholder for every identifier, name, address and free-text value (docs/game-log.md "Personal
/// Data"). A line whose values can't be found is described by its kind alone, so that nothing of it leaks.
/// </summary>
internal static class LogLineDescriber
{
    public static string Describe(GameLogKind kind, ReadOnlySpan<char> line, Placeholders placeholders)
    {
        var text = line.ToString();
        return kind switch
        {
            GameLogKind.LoadingScreenOpened => "loading screen opened",
            GameLogKind.MenuReady => $"main menu ready{Seconds(text)}",
            GameLogKind.InGame => $"in the universe{Place(text, placeholders)}{Seconds(text)}",
            GameLogKind.JoinedServer => $"joined a server{Join(text, placeholders)}",
            GameLogKind.LeftServer => "left the server",
            GameLogKind.ArmisticeEntered => "entered an armistice zone",
            GameLogKind.ArmisticeLeft => "left an armistice zone",
            GameLogKind.MonitoredSpaceEntered => "entered monitored space",
            GameLogKind.MonitoredSpaceLeft => "left monitored space",
            GameLogKind.ShipCalled => $"ship called{Called(text, placeholders)}",
            GameLogKind.QuantumTargeted => $"quantum target set{Ship(text, placeholders)}{Destination(text, placeholders)}",
            GameLogKind.QuantumArrived => $"quantum drive arrived{Ship(text, placeholders)}",
            GameLogKind.PlayerUnbound => "player unbound",
            GameLogKind.ClientSpawned => "client spawned",
            GameLogKind.BuildNamed => "build named",
            GameLogKind.Quit => "game quit",
            GameLogKind.JurisdictionEntered => "entered a jurisdiction",
            _ => kind.ToString(),
        };
    }

    /// <summary>The seconds a loading screen took, a number with no value of the player in it.</summary>
    private static string Seconds(string text)
    {
        var value = Between(text, " closed after ", " seconds");
        return value is not null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? string.Create(CultureInfo.InvariantCulture, $", loading took {seconds:0.0} s")
            : "";
    }

    private static string Place(string text, Placeholders placeholders) =>
        Between(text, "Loading screen for ", " : ") is { Length: > 0 } place ? $", spawn {placeholders.For("location", place)}" : "";

    private static string Join(string text, Placeholders placeholders)
    {
        var parts = new List<string>();
        foreach (var (name, kind, label) in new[] { ("address", "address", "address"), ("port", "port", "port"), ("shard", "shard", "shard"), ("locationId", "location", "location") })
        {
            if (Between(text, name + "[", "]") is { } value)
            {
                parts.Add($"{label} {placeholders.For(kind, value)}");
            }
        }

        return parts.Count == 0 ? "" : $" ({string.Join(", ", parts)})";
    }

    private static string Called(string text, Placeholders placeholders)
    {
        var parts = new List<string>();
        if (Between(text, "VehicleEntityId: [", "]") is { } vehicle)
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

    private static string Ship(string text, Placeholders placeholders)
    {
        var navigation = text.IndexOf("|CSCItemNavigation", StringComparison.Ordinal);
        if (navigation <= 0)
        {
            return "";
        }

        var bar = text.LastIndexOf('|', navigation - 1);
        var ship = bar < 0 ? "" : text[(bar + 1)..navigation].Trim();
        return ship.Length == 0 ? "" : $", ship {placeholders.For("ship", ship)}";
    }

    private static string Destination(string text, Placeholders placeholders) =>
        Between(text, "Player has selected point ", " as their destination") is { Length: > 0 } point ? $", destination {placeholders.For("location", point)}" : "";

    /// <summary>The text between two markers, or null when either is missing.</summary>
    private static string? Between(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return null;
        }

        from += start.Length;
        var to = text.IndexOf(end, from, StringComparison.Ordinal);
        return to < 0 ? null : text[from..to];
    }
}
