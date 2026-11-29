using System.Globalization;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Reads one line of <c>Game.log</c> (docs/game-log.md "Lines Worth Parsing"). A line is matched by its tag and
/// the fixed text of its message, never by its position, so that a reordered or extended line still matches.
/// It gives nothing for the other lines, which are nearly all of them, and never keeps or logs a line, since a
/// line holds personal data.
/// </summary>
internal static class GameLogParser
{
    private const string Menu = "Frontend_Main";

    /// <summary>
    /// The event a line says, or null for a line that is of no use or has no time.
    /// </summary>
    public static GameLogEvent? Parse(ReadOnlySpan<char> line)
    {
        if (!TryTime(line, out var time, out var message))
        {
            return null;
        }

        return Kind(message) is { } kind ? Event(kind, time, message) : (GameLogEvent?)null;
    }

    /// <summary>The longest name kept from a line; a longer one is no place or jurisdiction.</summary>
    private const int LongestName = 80;

    /// <summary>
    /// The line's event, with the one value kept from a line of some kinds. A value is null when the line holds
    /// none, or one that is not what it should be, so that nothing odd is kept.
    /// </summary>
    private static GameLogEvent Event(GameLogKind kind, DateTimeOffset time, ReadOnlySpan<char> message) => kind switch
    {
        GameLogKind.BuildNamed => new BuildNamedLine(time, Build(message)),
        GameLogKind.InGame => new InGameLine(time, Name(Between(message, "Loading screen for ", " : "))),
        GameLogKind.JurisdictionEntered => new JurisdictionEnteredLine(time, Name(Between(message, "Added notification \"Entered ", " Jurisdiction"))),
        GameLogKind.QuantumTargeted => new QuantumTargetedLine(time, Name(Between(message, "Player has selected point ", " as their destination"))),
        _ => new MarkerLine(kind, time),
    };

    /// <summary>The build number of <c>Build(13220821)</c>, when it is only digits.</summary>
    private static string? Build(ReadOnlySpan<char> message)
    {
        var build = Between(message, "Build(", ")");
        foreach (var character in build)
        {
            if (!char.IsAsciiDigit(character))
            {
                return null;
            }
        }

        return build.IsEmpty ? null : build.ToString();
    }

    private static string? Name(ReadOnlySpan<char> name)
    {
        name = name.Trim();
        foreach (var character in name)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return name.IsEmpty || name.Length > LongestName ? null : name.ToString();
    }

    /// <summary>The text between two markers, or nothing when either is missing.</summary>
    private static ReadOnlySpan<char> Between(ReadOnlySpan<char> message, string start, string end)
    {
        var from = message.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return default;
        }

        var rest = message[(from + start.Length)..];
        var to = rest.IndexOf(end, StringComparison.Ordinal);
        return to < 0 ? default : rest[..to];
    }

    /// <summary>
    /// The time of a line, <c>&lt;2026-01-01T12:00:00.000Z&gt;</c>, and the rest of it. A line with none, as in
    /// a dump, or the second line of a message, has no event.
    /// </summary>
    internal static bool TryTime(ReadOnlySpan<char> line, out DateTimeOffset time, out ReadOnlySpan<char> message)
    {
        time = default;
        message = default;
        if (line.Length < 3 || line[0] != '<')
        {
            return false;
        }

        var end = line.IndexOf('>');
        if (end < 0 || end > 40)
        {
            return false;
        }

        if (!DateTimeOffset.TryParse(line[1..end], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time))
        {
            return false;
        }

        message = line[(end + 1)..];
        return true;
    }

    private static GameLogKind? Kind(ReadOnlySpan<char> message)
    {
        if (message.Contains("[CGlobalGameUI::OpenLoadingScreen] Started", StringComparison.Ordinal))
        {
            return GameLogKind.LoadingScreenOpened;
        }

        if (message.Contains("Loading screen for ", StringComparison.Ordinal) && message.Contains(" closed after ", StringComparison.Ordinal))
        {
            return LoadingScreenClosed(message);
        }

        if (message.Contains("<Join PU>", StringComparison.Ordinal))
        {
            return GameLogKind.JoinedServer;
        }

        if (message.Contains("<Channel Disconnected>", StringComparison.Ordinal))
        {
            // The menu's local server closing at a join says "Nub destroyed" and is no leave.
            return message.Contains("cause=30016", StringComparison.Ordinal) && message.Contains("Player requested disconnect", StringComparison.Ordinal)
                ? GameLogKind.LeftServer
                : null;
        }

        if (message.Contains("<SHUDEvent_OnNotification> Added notification \"", StringComparison.Ordinal))
        {
            return Notification(message);
        }

        if (message.Contains("<CEntityComponentShipListProvider::SetVehicleSpawningInformations>", StringComparison.Ordinal))
        {
            return GameLogKind.ShipCalled;
        }

        if (message.Contains("<Player Selected Quantum Target - Local>", StringComparison.Ordinal))
        {
            return GameLogKind.QuantumTargeted;
        }

        if (message.Contains("<Quantum Drive Arrived - Arrived at Final Destination>", StringComparison.Ordinal))
        {
            return GameLogKind.QuantumArrived;
        }

        if (message.Contains("<Recv Unbind Batch Add Player>", StringComparison.Ordinal))
        {
            return GameLogKind.PlayerUnbound;
        }

        if (message.Contains("BackupNameAttachment=\"", StringComparison.Ordinal) && message.Contains("Build(", StringComparison.Ordinal))
        {
            return GameLogKind.BuildNamed;
        }

        if (message.Contains("<SystemQuit> CSystem::Quit invoked", StringComparison.Ordinal))
        {
            return GameLogKind.Quit;
        }

        return message.Contains("[CSessionManager::OnClientSpawned] Spawned!", StringComparison.Ordinal) ? GameLogKind.ClientSpawned : null;
    }

    /// <summary>
    /// The menu is ready when the loading screen that closed was the main menu's; any other place is the
    /// player's spawn in the universe, whatever the rules say.
    /// </summary>
    private static GameLogKind LoadingScreenClosed(ReadOnlySpan<char> message)
    {
        var start = message.IndexOf("Loading screen for ", StringComparison.Ordinal) + "Loading screen for ".Length;
        var place = message[start..];
        var space = place.IndexOf(' ');
        if (space >= 0)
        {
            place = place[..space];
        }

        return place.Equals(Menu, StringComparison.Ordinal) ? GameLogKind.MenuReady : GameLogKind.InGame;
    }

    /// <summary>
    /// The zone notifications. Only <c>Added notification</c> counts, never <c>UpdateNotificationItem</c>,
    /// which repeats each one as it fades.
    /// </summary>
    private static GameLogKind? Notification(ReadOnlySpan<char> message)
    {
        if (message.Contains("Added notification \"Entering Armistice Zone", StringComparison.Ordinal))
        {
            return GameLogKind.ArmisticeEntered;
        }

        if (message.Contains("Added notification \"Leaving Armistice Zone", StringComparison.Ordinal))
        {
            return GameLogKind.ArmisticeLeft;
        }

        if (message.Contains("Added notification \"Entered Monitored Space", StringComparison.Ordinal))
        {
            return GameLogKind.MonitoredSpaceEntered;
        }

        if (message.Contains("Added notification \"Exited Monitored Space", StringComparison.Ordinal))
        {
            return GameLogKind.MonitoredSpaceLeft;
        }

        return message.Contains("Added notification \"Entered ", StringComparison.Ordinal) && message.Contains(" Jurisdiction", StringComparison.Ordinal)
            ? GameLogKind.JurisdictionEntered
            : null;
    }
}
