using System.Buffers;
using System.Globalization;

namespace Quartermaster.Game.GameLog;

/// <summary>
/// Reads one line of <c>Game.log</c> (docs/game-log-lines.md "Lines Worth Parsing", docs/game-log-travel.md). A line is matched by its tag and
/// the fixed text of its message, never by its position, so that a reordered or extended line still matches.
/// It gives nothing for the other lines, which are nearly all of them, and never keeps or logs a line, since a
/// line holds personal data. A purchase and a claim are each a request and its answer, two lines, so the parser holds
/// a request until its answer, one parser for each run of the game (<see cref="Reset"/>).
/// </summary>
public sealed class GameLogParser
{
    /// <summary>
    /// How long after its request an answer still confirms it. The shop's answer came within 5 s of each of the
    /// developer's 526 purchases on build 13220821, and a timed-out one after 10 s.
    /// </summary>
    public static readonly TimeSpan AnswerWindow = TimeSpan.FromSeconds(30);

    private const string ShopAnswer = "::RmShopFlowResponse>";

    private const string ClaimSent = "<Claim request sent>";

    private const string ClaimAnswer = "<RmTokenResponseClaim>";

    private const string BlueprintReceived = "Added notification \"Received Blueprint: ";

    /// <summary>The tag's start of the provider of a standard item's purchase, whose answer has no <c>type[…]</c>.</summary>
    private const string ShoppingProvider = "<CEntityComponentShoppingProvider::";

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
            "::SendShopBuyRequest>",
            "::SendStandardItemBuyRequest>",
            ShopAnswer,
            ClaimSent,
            ClaimAnswer,
        ],
        StringComparison.Ordinal);

    /// <summary>The time's formats: UTC, with milliseconds as the game writes it, or without.</summary>
    private static readonly string[] TimeFormats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", "yyyy-MM-dd'T'HH:mm:ssK"];

    /// <summary>
    /// The purchase whose answer is awaited, with its request's time; null when none is. One is held, never a queue:
    /// in the developer's logs a request went unanswered a few times, and never was a second request sent before the
    /// first one's answer, so that a queue would pair an unanswered request with the next one's answer.
    /// </summary>
    private Purchase? _purchase;

    /// <summary>When the claim whose answer is awaited was sent; null when none is.</summary>
    private DateTimeOffset? _claim;

    /// <summary>When the run of the game began; a request older than it is of an earlier run, and is never held.</summary>
    private DateTimeOffset? _since;

    /// <summary>
    /// Forgets a request awaiting its answer, as at a new run of the game, and from <paramref name="since"/>, the run's
    /// start, holds no request older than it, so that an answer in this run never confirms the old log's request.
    /// </summary>
    public void Reset(DateTimeOffset? since = null)
    {
        _purchase = null;
        _claim = null;
        _since = since;
    }

    /// <summary>The event a line says, or null for a line that is of no use or has no time.</summary>
    public GameLogEvent? Parse(ReadOnlySpan<char> line) =>
        Parse(line, out var found) == ParsedLine.Event ? found : (GameLogEvent?)null;

    /// <summary>
    /// What a line is, and its event when it has one. Only a line of the shape <c>&lt;…&gt;</c> at its start is
    /// looked at further, and its time is parsed only after a kind matched, so that a line that matches nothing
    /// costs one pass over it and no parse. So a line whose time is not a time, and that matches nothing, is
    /// <see cref="ParsedLine.Unrecognised"/>; one that matches is <see cref="ParsedLine.NoTime"/>.
    /// </summary>
    public ParsedLine Parse(ReadOnlySpan<char> line, out GameLogEvent found)
    {
        found = default;
        if (!TrySplit(line, out var stamp, out var message))
        {
            return ParsedLine.NoTime;
        }

        if (message.IndexOfAny(Markers) < 0)
        {
            return ParsedLine.Unrecognised;
        }

        var kind = Kind(message);
        var part = kind is null ? PartOf(message) : null;
        if (kind is null && part is null)
        {
            return ParsedLine.Unrecognised;
        }

        if (!DateTimeOffset.TryParseExact(stamp, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time))
        {
            return ParsedLine.NoTime;
        }

        if (part is { } step)
        {
            return Take(step, time, message, out found);
        }

        found = Event(kind!.Value, time, message);
        return ParsedLine.Event;
    }

    /// <summary>The lines that are a request or its answer, which make an event only as a pair.</summary>
    private enum Part
    {
        PurchaseRequest,
        ShopAnswer,
        ClaimRequest,
        ClaimAnswer,
    }

    /// <summary>A purchase's request: its time and the values read from it, each null when it is not what it should be.</summary>
    /// <param name="Standard">Whether the shopping provider sent it, a standard item's purchase, whose answer is its provider's too.</param>
    private sealed record Purchase(DateTimeOffset Time, bool Standard, string? Shop, string? Item, int? Quantity, decimal? ClientPrice);

    private static Part? PartOf(ReadOnlySpan<char> message)
    {
        if ((message.Contains("::SendShopBuyRequest>", StringComparison.Ordinal) || message.Contains("::SendStandardItemBuyRequest>", StringComparison.Ordinal))
            && message.Contains("Sending SShopBuyRequest", StringComparison.Ordinal))
        {
            return Part.PurchaseRequest;
        }

        if (message.Contains(ShopAnswer, StringComparison.Ordinal))
        {
            return Part.ShopAnswer;
        }

        if (message.Contains(ClaimSent, StringComparison.Ordinal))
        {
            return Part.ClaimRequest;
        }

        return message.Contains(ClaimAnswer, StringComparison.Ordinal) ? Part.ClaimAnswer : null;
    }

    /// <summary>
    /// Holds a request until its answer, and makes the event when the answer confirms it within
    /// <see cref="AnswerWindow"/>. A request held replaces the one before it, which no answer confirmed.
    /// </summary>
    private ParsedLine Take(Part part, DateTimeOffset time, ReadOnlySpan<char> message, out GameLogEvent found)
    {
        found = default;
        if (part is Part.PurchaseRequest or Part.ClaimRequest && time < _since)
        {
            return ParsedLine.Part;
        }

        switch (part)
        {
            case Part.PurchaseRequest:
                _purchase = new Purchase(
                    time,
                    message.Contains(ShoppingProvider, StringComparison.Ordinal),
                    ShopName(Between(message, "shopName[", "]")),
                    Identifier(Between(message, "itemName[", "]")),
                    Quantity(Between(message, "quantity[", "]")),
                    Price(Between(message, "client_price[", "]")));
                return ParsedLine.Part;
            case Part.ShopAnswer:
                return ShopAnswered(time, message, out found);
            case Part.ClaimRequest:
                _claim = time;
                return ParsedLine.Part;
            default:
                var sent = _claim;
                _claim = null;
                if (sent is { } at && Answered(at, time) && Word(After(message, "result: ")).Equals("Success", StringComparison.Ordinal))
                {
                    found = new MarkerLine(GameLogKind.Claimed, time);
                    return ParsedLine.Event;
                }

                return ParsedLine.Part;
        }
    }

    /// <summary>
    /// A shop's answer. One from the other provider than the request's, or of a sale (<c>type[Selling]</c>), is no
    /// answer to the purchase, and one that waits (<c>WaitingForPendingResult</c>) is followed by the answer, so each
    /// leaves the request held. Any other answer ends it, and only <c>Success</c> confirms it.
    /// </summary>
    private ParsedLine ShopAnswered(DateTimeOffset time, ReadOnlySpan<char> message, out GameLogEvent found)
    {
        found = default;
        var type = Between(message, "type[", "]");
        var result = Between(message, "result[", "]");
        if (_purchase is { } held && held.Standard != message.Contains(ShoppingProvider, StringComparison.Ordinal))
        {
            return ParsedLine.Part;
        }

        if ((!type.IsEmpty && !type.Equals("Buying", StringComparison.Ordinal)) || result.Equals("WaitingForPendingResult", StringComparison.Ordinal))
        {
            return ParsedLine.Part;
        }

        var purchase = _purchase;
        _purchase = null;
        if (purchase is null || !Answered(purchase.Time, time) || !result.Equals("Success", StringComparison.Ordinal))
        {
            return ParsedLine.Part;
        }

        found = new PurchasedLine(time, purchase.Shop, purchase.Item, purchase.Quantity, purchase.ClientPrice);
        return ParsedLine.Event;
    }

    /// <summary>Whether an answer at <paramref name="time"/> is in time for a request at <paramref name="requested"/>.</summary>
    private static bool Answered(DateTimeOffset requested, DateTimeOffset time) =>
        time >= requested && time - requested <= AnswerWindow;

    /// <summary>The text after a marker, or nothing when it is missing.</summary>
    private static ReadOnlySpan<char> After(ReadOnlySpan<char> message, string start)
    {
        var from = message.IndexOf(start, StringComparison.Ordinal);
        return from < 0 ? default : message[(from + start.Length)..];
    }

    /// <summary>The ASCII letters at the text's start.</summary>
    private static ReadOnlySpan<char> Word(ReadOnlySpan<char> text)
    {
        var end = 0;
        while (end < text.Length && char.IsAsciiLetter(text[end]))
        {
            end++;
        }

        return text[..end];
    }

    /// <summary>
    /// A shop's internal name: letters, digits, <c>_</c> and <c>-</c>, at most 80 characters. The <c>-</c> is in more than
    /// a quarter of the names on build 13220821.
    /// </summary>
    private static string? ShopName(ReadOnlySpan<char> text) => Identifier(text, hyphen: true);

    /// <summary>A quantity: a whole number above 0, of at most 9 digits.</summary>
    private static int? Quantity(ReadOnlySpan<char> text) =>
        IsDigits(text) && text.Length <= 9 && int.Parse(text, CultureInfo.InvariantCulture) is var quantity and > 0 ? quantity : null;

    /// <summary>A price: digits with at most one decimal point, no sign or exponent, at most 80 characters.</summary>
    private static decimal? Price(ReadOnlySpan<char> text) =>
        !text.IsEmpty && text.Length <= LongestName && char.IsAsciiDigit(text[0])
            && decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price)
            ? price
            : null;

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
            Identifier(Between(message, " contract [", "]")),
            Id(Between(message, "contractDefinitionId[", "]"))),
        GameLogKind.BlueprintReceived => new BlueprintReceivedLine(time, NotificationText(message, BlueprintReceived)),
        _ => new MarkerLine(kind, time),
    };

    /// <summary>
    /// A notification's text after its fixed start, up to the <c>: " [</c> that ends it, as a name; null when the end is
    /// missing or the text is no name.
    /// </summary>
    private static string? NotificationText(ReadOnlySpan<char> message, string start)
    {
        var text = After(message, start);
        var end = text.IndexOf(NotificationEnd, StringComparison.Ordinal);
        return end < 0 ? null : Name(text[..end]);
    }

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

    /// <summary>
    /// A name the game defines, as a contract's definition or an item's class name: only letters, digits and <c>_</c>, and
    /// <c>-</c> where <paramref name="hyphen"/> allows it, at most 80 characters (ADR 0022).
    /// </summary>
    private static string? Identifier(ReadOnlySpan<char> text, bool hyphen = false)
    {
        if (text.IsEmpty || text.Length > LongestName)
        {
            return null;
        }

        foreach (var character in text)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_' && !(hyphen && character == '-'))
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
    /// The zone notifications, the death's, a contract's accept and a blueprint received. Only <c>Added notification</c> counts, never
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

        if (message.Contains(BlueprintReceived, StringComparison.Ordinal))
        {
            return GameLogKind.BlueprintReceived;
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
