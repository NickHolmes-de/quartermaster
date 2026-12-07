using System.Buffers;
using System.Globalization;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Reads one line of <c>Game.log</c> (docs/game-log-lines.md "Lines Worth Parsing", docs/game-log-travel.md). A line is matched by its tag and
/// the fixed text of its message, never by its position, so that a reordered or extended line still matches.
/// It gives nothing for the other lines, which are nearly all of them, and never keeps or logs a line, since a
/// line holds personal data.
/// </summary>
public static class GameLogParser
{
    private const string Menu = "Frontend_Main";

    private const string LoadingScreenFor = "Loading screen for ";

    private const string ProjectedStart = "Projected Start Location is ";

    private const string ContractAccepted = "Added notification \"Contract Accepted: ";

    /// <summary>What ends a notification's text, which may itself hold quote marks.</summary>
    private const string NotificationEnd = ": \" [";

    private const string EndMission = "<EndMission>";

    private const string CreateMarker = "<CLocalMissionPhaseMarker::CreateMarker>";

    /// <summary>
    /// The first marker each kind is matched by, so that one pass over a line rejects nearly all of them before
    /// any kind is tried.
    /// </summary>
    private static readonly SearchValues<string> Markers = SearchValues.Create(
        [
            "[CGlobalGameUI::OpenLoadingScreen] Started",
            LoadingScreenFor,
            "<Join PU>",
            "<Channel Disconnected>",
            "<SHUDEvent_OnNotification> Added notification \"",
            "<CEntityComponentShipListProvider::SetVehicleSpawningInformations>",
            "<Player Selected Quantum Target - Local>",
            "<Quantum Drive Arrived - Arrived at Final Destination>",
            "<Calculate Route>",
            "<Recv Unbind Batch Add Player>",
            "BackupNameAttachment=\"",
            "<SystemQuit> CSystem::Quit invoked",
            "[CSessionManager::OnClientSpawned] Spawned!",
            EndMission,
            CreateMarker,
        ],
        StringComparison.Ordinal);

    /// <summary>The time's formats: UTC, with milliseconds as the game writes it, or without.</summary>
    private static readonly string[] TimeFormats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", "yyyy-MM-dd'T'HH:mm:ssK"];

    /// <summary>The event a line says, or null for a line that is of no use or has no time.</summary>
    public static GameLogEvent? Parse(ReadOnlySpan<char> line) =>
        Parse(line, out var found) == ParsedLine.Event ? found : (GameLogEvent?)null;

    /// <summary>
    /// What a line is, and its event when it has one. Only a line of the shape <c>&lt;…&gt;</c> at its start is
    /// looked at further, and its time is parsed only after a kind matched, so that a line that matches nothing
    /// costs one pass over it and no parse. So a line whose time is not a time, and that matches nothing, is
    /// <see cref="ParsedLine.Unrecognised"/>; one that matches is <see cref="ParsedLine.NoTime"/>.
    /// </summary>
    public static ParsedLine Parse(ReadOnlySpan<char> line, out GameLogEvent found)
    {
        found = default;
        if (!TrySplit(line, out var stamp, out var message))
        {
            return ParsedLine.NoTime;
        }

        if (message.IndexOfAny(Markers) < 0 || Kind(message) is not { } kind)
        {
            return ParsedLine.Unrecognised;
        }

        if (!DateTimeOffset.TryParseExact(stamp, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
        {
            return ParsedLine.NoTime;
        }

        found = Event(kind, time, message);
        return ParsedLine.Event;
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
        GameLogKind.QuantumTargeted => new QuantumTargetedLine(time, Destination(message)),
        GameLogKind.RouteCalculated => new RouteCalculatedLine(time, Name(Between(message, ProjectedStart, " for route to destination"))),
        GameLogKind.ContractAccepted => Accepted(time, message),
        GameLogKind.ContractEnded => new ContractEndedLine(time, Id(Between(message, "MissionId[", "]")), End(Between(message, "CompletionType[", "]"))),
        GameLogKind.ObjectiveMarked => new ObjectiveMarkedLine(
            time,
            Id(Between(message, "missionId [", "]")),
            Definition(Between(message, " contract [", "]")),
            Id(Between(message, "contractDefinitionId[", "]"))),
        _ => new MarkerLine(kind, time),
    };

    /// <summary>
    /// A contract's accept: its title, the text up to the <c>: " [</c> that ends the notification, never up to the next
    /// <c>"</c>, since a title can hold quote marks; and its ID, read only after the title, so that no title can
    /// stand in for it.
    /// </summary>
    private static ContractAcceptedLine Accepted(DateTimeOffset time, ReadOnlySpan<char> message)
    {
        var start = message.IndexOf(ContractAccepted, StringComparison.Ordinal) + ContractAccepted.Length;
        var text = message[start..];
        var end = text.IndexOf(NotificationEnd, StringComparison.Ordinal);
        if (end < 0)
        {
            return new ContractAcceptedLine(time, null, null);
        }

        var after = text[(end + NotificationEnd.Length)..];
        return new ContractAcceptedLine(time, Id(Between(after, "MissionId: [", "]")), Name(text[..end]));
    }

    /// <summary>
    /// An ID, when it is a GUID in its usual form and not the empty one, which names no contract, as <c>Contract
    /// Shared</c>'s does.
    /// </summary>
    private static Guid? Id(ReadOnlySpan<char> text) =>
        Guid.TryParseExact(text, "D", out var id) && id != Guid.Empty ? id : null;

    /// <summary>A contract's definition, when it is only letters, digits and <c>_</c>, at most 80 characters (ADR 0022).</summary>
    private static string? Definition(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text.Length > LongestName)
        {
            return null;
        }

        foreach (var character in text)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return null;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// How a contract ended, from its <c>CompletionType</c>: <c>Complete</c>, <c>Fail</c> and <c>Abandon</c> by name,
    /// and any other word <see cref="ContractEnd.Ended"/>. Anything but a word of letters is no end.
    /// </summary>
    private static ContractEnd? End(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || text.Length > LongestName)
        {
            return null;
        }

        foreach (var character in text)
        {
            if (!char.IsAsciiLetter(character))
            {
                return null;
            }
        }

        return text switch
        {
            "Complete" => ContractEnd.Completed,
            "Fail" => ContractEnd.Failed,
            "Abandon" => ContractEnd.Abandoned,
            _ => ContractEnd.Ended,
        };
    }

    /// <summary>The build number of <c>Build(13220821)</c>, when it is only digits.</summary>
    private static string? Build(ReadOnlySpan<char> message)
    {
        var build = Between(message, "Build(", ")");
        return IsDigits(build) ? build.ToString() : null;
    }

    /// <summary>
    /// A quantum target's destination, when it is a name. One that is only digits is an entity ID, as every target
    /// on PTU build 13284307 named, so it is dropped: no ID from the log is kept (DATA-4).
    /// </summary>
    private static string? Destination(ReadOnlySpan<char> message)
    {
        var destination = Name(Between(message, "Player has selected point ", " as their destination"));
        return destination is null || IsDigits(destination) ? null : destination;
    }

    /// <summary>Whether the text is one or more ASCII digits and nothing else.</summary>
    private static bool IsDigits(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return !text.IsEmpty;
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
    /// Splits a line into its time, <c>&lt;2026-01-01T12:00:00.000Z&gt;</c> without the brackets, and the rest of
    /// it, by shape only: the time is not parsed here.
    /// </summary>
    private static bool TrySplit(ReadOnlySpan<char> line, out ReadOnlySpan<char> stamp, out ReadOnlySpan<char> message)
    {
        stamp = default;
        message = default;
        if (line.Length < 3 || line[0] != '<')
        {
            return false;
        }

        var end = line.IndexOf('>');
        if (end is < 2 or > 40)
        {
            return false;
        }

        stamp = line[1..end];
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

        // Only this tag: <Calculate Route!> is a line of another shape.
        if (message.Contains("<Calculate Route>", StringComparison.Ordinal) && message.Contains(ProjectedStart, StringComparison.Ordinal))
        {
            return GameLogKind.RouteCalculated;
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

        if (message.Contains(EndMission, StringComparison.Ordinal) && message.Contains("Ending mission for player.", StringComparison.Ordinal))
        {
            return GameLogKind.ContractEnded;
        }

        if (message.Contains(CreateMarker, StringComparison.Ordinal) && message.Contains("Creating objective marker:", StringComparison.Ordinal))
        {
            return GameLogKind.ObjectiveMarked;
        }

        return message.Contains("[CSessionManager::OnClientSpawned] Spawned!", StringComparison.Ordinal) ? GameLogKind.ClientSpawned : null;
    }

    /// <summary>
    /// The menu is ready when the loading screen that closed was the main menu's; any other place is the
    /// player's spawn in the universe, whatever the rules say.
    /// </summary>
    private static GameLogKind LoadingScreenClosed(ReadOnlySpan<char> message)
    {
        var start = message.IndexOf(LoadingScreenFor, StringComparison.Ordinal) + LoadingScreenFor.Length;
        var place = message[start..];
        var space = place.IndexOf(' ');
        if (space >= 0)
        {
            place = place[..space];
        }

        return place.Equals(Menu, StringComparison.Ordinal) ? GameLogKind.MenuReady : GameLogKind.InGame;
    }

    /// <summary>
    /// The zone notifications, the death's and a contract's accept. Only <c>Added notification</c> counts, never
    /// <c>UpdateNotificationItem</c>, which repeats each one as it fades. The other contract notifications
    /// (<c>Contract Complete</c>, <c>Contract Failed</c>, <c>Contract Shared</c>, <c>Contract Available</c>) are not
    /// parsed: <c>&lt;EndMission&gt;</c> says the end, and the rest are offers (ADR 0022).
    /// </summary>
    private static GameLogKind? Notification(ReadOnlySpan<char> message)
    {
        if (message.Contains(ContractAccepted, StringComparison.Ordinal))
        {
            return GameLogKind.ContractAccepted;
        }

        if (message.Contains("Added notification \"Standby, Local Emergency Services Are En Route", StringComparison.Ordinal))
        {
            return GameLogKind.PlayerDied;
        }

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
