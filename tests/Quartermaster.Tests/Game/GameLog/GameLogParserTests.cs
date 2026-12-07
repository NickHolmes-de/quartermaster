using Quartermaster.Game.GameLog;

namespace Quartermaster.Tests.Game.GameLog;

/// <summary>The lines are made up, in the shapes of docs/game-log-lines.md and docs/game-log-travel.md, never taken from a real log.</summary>
public class GameLogParserTests
{
    private const string Stamp = "<2026-01-01T12:00:00.250Z>";

    private static readonly DateTimeOffset Time = new(2026, 1, 1, 12, 0, 0, 250, TimeSpan.Zero);

    /// <summary>Made-up lines in the shapes of docs/game-log-lines.md and docs/game-log-travel.md, with the event each means.</summary>
    public static TheoryData<string, int, string?> Lines() => new()
    {
        { "[CGlobalGameUI::OpenLoadingScreen] Started", (int)GameLogKind.LoadingScreenOpened, null },
        { "Loading screen for Frontend_Main : SC_Frontend closed after 1.50 seconds", (int)GameLogKind.MenuReady, null },
        { "Loading screen for Nyx : SC_Frontend closed after 30.00 seconds", (int)GameLogKind.InGame, "Nyx" },
        { "Loading screen for pu : SC_Default closed after 12.00 seconds", (int)GameLogKind.InGame, "pu" },
        { "[Notice] <Join PU> address[192.0.2.1] port[1000] shard[shard_x] locationId[1] [Team_GameServices][GIM][Matchmaking]", (int)GameLogKind.JoinedServer, null },
        { "[Notice] <Channel Disconnected> cause=30016 reason=\"Remote Disconnect - Player requested disconnect\" frame=1 [Team_Network]", (int)GameLogKind.LeftServer, null },
        { "[Notice] <SystemQuit> CSystem::Quit invoked with - cause=30016, reason=Quit via console command, exitCode=0", (int)GameLogKind.Quit, null },
        { "BackupNameAttachment=\" Build(1234567) 01 Jan 26 (13 00 00)\"  -- used by backup system", (int)GameLogKind.BuildNamed, "1234567" },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entering Armistice Zone - Combat Prohibited: \" [5] to queue.", (int)GameLogKind.ArmisticeEntered, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Leaving Armistice Zone - Caution Advised: \" [5] to queue.", (int)GameLogKind.ArmisticeLeft, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered Monitored Space: \" [5] to queue.", (int)GameLogKind.MonitoredSpaceEntered, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Exited Monitored Space: \" [5] to queue.", (int)GameLogKind.MonitoredSpaceLeft, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered UEE Jurisdiction: \" [5] to queue.", (int)GameLogKind.JurisdictionEntered, "UEE" },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Entered People's Alliance Jurisdiction: \" [5] to queue.", (int)GameLogKind.JurisdictionEntered, "People's Alliance" },
        { "[Notice] <CEntityComponentShipListProvider::SetVehicleSpawningInformations> SetVehicleSpawningInformations - VehicleEntityId: [1], LandingArea: someone's", (int)GameLogKind.ShipCalled, null },
        { "[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point Somewhere Station as their destination, routing locally", (int)GameLogKind.QuantumTargeted, "Somewhere Station" },
        { $"{Route}Somewhere Station for route to destination somewhere_station-001 [Team_X][QuantumTravel]", (int)GameLogKind.RouteCalculated, "Somewhere Station" },
        { $"{Route}Trailing  for route to destination trailing-001 [Team_X][QuantumTravel]", (int)GameLogKind.RouteCalculated, "Trailing" },
        { "[Notice] <Quantum Drive Arrived - Arrived at Final Destination> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::OnQuantumDriveArrived|Quantum Drive has arrived", (int)GameLogKind.QuantumArrived, null },
        { "[Notice] <Recv Unbind Batch Add Player> Unbind Batch Add sent for player in batch 3 [Team_Network]", (int)GameLogKind.PlayerUnbound, null },
        { "[CSessionManager::OnClientSpawned] Spawned!", (int)GameLogKind.ClientSpawned, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Standby, Local Emergency Services Are En Route: \" [5] to queue.", (int)GameLogKind.PlayerDied, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"CrimeStat Rating Increased: \" [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: []", (int)GameLogKind.CrimeStatRaised, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Bleeding: You are bleeding and will lose health. Use something.\" [5] to queue.", (int)GameLogKind.Bleeding, null },
        { "[Notice] <SHUDEvent_OnNotification> Added notification \"Incapacitated: While incapacitated, ask others to revive you.\" [5] to queue.", (int)GameLogKind.Incapacitated, null },
    };

    /// <summary>Lines that look useful and are not (docs/game-log.md "Lines Not to Parse"), or that must not match.</summary>
    public static TheoryData<string> Ignored() => new()
    {
        "[Notice] <UpdateNotificationItem> Added notification \"Entering Armistice Zone - Combat Prohibited: \" Next",
        "[Notice] <SHUDEvent_OnNotification> Added notification \"Hangar Request Completed: \" [3] to queue.",
        "[Notice] <Channel Disconnected> cause=30010 reason=\"Nub destroyed\" gamerules=\"SC_Frontend\"",
        "[Notice] <Local Route Guard - Server Rerouted> something",
        "[Notice] <Adding non kept item [CSCActorCorpseUtils::Foo]> something",
        "Large Hangar [Team_GameServices][ASOP]",
        "[Notice] <Calculate Route!> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::CalculateRoute|Projected Start Location is Somewhere Station for route to destination somewhere_station-001",
        $"{Notification}\"Contract Complete: Example Bounty: \" [5] to queue. New queue size: 1, MissionId: [{ContractText}], ObjectiveId: []",
        $"{Notification}\"Contract Failed: Example Bounty: \" [5] to queue. New queue size: 1, MissionId: [{ContractText}], ObjectiveId: []",
        $"{Notification}\"Contract Shared: Example Bounty: \" [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: []",
        $"{Notification}\"Contract Available: Example Bounty: \" [5] to queue. New queue size: 1, MissionId: [{ContractText}], ObjectiveId: []",
        $"[Notice] <MissionEnded> Received MissionEnded push message for: mission_id {ContractText} - mission_state MISSION_STATE_COMPLETED [Team_GameServices][Missions]",
        $"[Notice] <CommsNotifications> SendCommsNotification +Missions.Organization.Example,Missions.CommsNotifications.MissionAccept - [1] - Mission: [{ContractText}], Player: Someone[1]",
        string.Empty,
    };

    private const string ContractText = "0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b";

    private const string DefinitionIdText = "7d6c5b4a-3f2e-4d1c-9b8a-7f6e5d4c3b2a";

    private static readonly Guid Contract = Guid.Parse(ContractText);

    private static readonly Guid DefinitionId = Guid.Parse(DefinitionIdText);

    private static string Accept(string title, string id) =>
        $"{Stamp} {Notification}\"Contract Accepted: {title}: \" [5] to queue. New queue size: 1, MissionId: [{id}], ObjectiveId: [1] [Team_CoreGameplayFeatures][Missions][Comms]";

    private static string EndLine(string id, string completion) =>
        $"{Stamp} [Notice] <EndMission> Ending mission for player. MissionId[{id}] Player[Someone] PlayerId[1234] CompletionType[{completion}] Reason[Something] [Team_MissionFeatures][Missions]";

    private static string Marker(string id, string definition, string definitionId) =>
        $"{Stamp} [Notice] <CLocalMissionPhaseMarker::CreateMarker> Creating objective marker: missionId [{id}], generator name [Something], contract [{definition}], contractDefinitionId[{definitionId}], objectiveId [1], markerEntityId [1], zoneHostId [1], position [1,2,3] [Team_MissionFeatures][Missions]";

    [Fact]
    public void Parse_AContractAccepted_GivesItsIdAndTitle_AQuoteMarkIncluded() =>
        Assert.Equal(
            new ContractAcceptedLine(Time, Contract, "The \"Example\" Bounty"),
            new GameLogParser().Parse(Accept("The \"Example\" Bounty", ContractText))?.Value);

    [Fact]
    public void ContractAcceptedLine_ItsText_LeavesTheTitleOut()
    {
        var text = new ContractAcceptedLine(Time, Contract, "Madeup Title").ToString();

        Assert.DoesNotContain("Madeup", text, StringComparison.Ordinal);
        Assert.Contains(ContractText, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_AContractAccepted_ReadsItsIdOnlyAfterTheTitle() =>
        Assert.Equal(
            new ContractAcceptedLine(Time, Contract, $"A MissionId: [{DefinitionIdText}] B"),
            new GameLogParser().Parse(Accept($"A MissionId: [{DefinitionIdText}] B", ContractText))?.Value);

    [Theory]
    [InlineData("Example Bounty", "not-a-guid", null, "Example Bounty")]
    [InlineData("Example Bounty", "00000000-0000-0000-0000-000000000000", null, "Example Bounty")]
    [InlineData("a\u001b[2Jb", ContractText, ContractText, null)]
    public void Parse_AContractAcceptedWithAMalformedValue_DropsThatValue(string title, string id, string? expectedId, string? expectedTitle) =>
        Assert.Equal(
            new ContractAcceptedLine(Time, expectedId is null ? null : Guid.Parse(expectedId), expectedTitle),
            new GameLogParser().Parse(Accept(title, id))?.Value);

    [Fact]
    public void Parse_AContractAcceptedWithoutItsNotificationsEnd_KeepsNoValue() =>
        Assert.Equal(
            new ContractAcceptedLine(Time, null, null),
            new GameLogParser().Parse($"{Stamp} {Notification}\"Contract Accepted: Example Bounty\" MissionId: [{ContractText}]")?.Value);

    [Theory]
    [InlineData("Complete", ContractEnd.Completed)]
    [InlineData("Fail", ContractEnd.Failed)]
    [InlineData("Abandon", ContractEnd.Abandoned)]
    [InlineData("Deactivate", ContractEnd.Ended)]
    [InlineData("SomethingNew", ContractEnd.Ended)]
    public void Parse_AnEndMission_GivesItsIdAndEnd(string completion, ContractEnd end) =>
        Assert.Equal(new ContractEndedLine(Time, Contract, end), new GameLogParser().Parse(EndLine(ContractText, completion))?.Value);

    [Theory]
    [InlineData("not-a-guid", "Complete", null, ContractEnd.Completed)]
    [InlineData(ContractText, "", ContractText, null)]
    [InlineData(ContractText, "Com plete", ContractText, null)]
    [InlineData(ContractText, "Complete_1", ContractText, null)]
    public void Parse_AnEndMissionWithAMalformedValue_DropsThatValue(string id, string completion, string? expectedId, ContractEnd? expectedEnd) =>
        Assert.Equal(
            new ContractEndedLine(Time, expectedId is null ? null : Guid.Parse(expectedId), expectedEnd),
            new GameLogParser().Parse(EndLine(id, completion))?.Value);

    [Fact]
    public void Parse_AnObjectiveMarker_GivesTheContractItsDefinitionAndTheDefinitionsId() =>
        Assert.Equal(
            new ObjectiveMarkedLine(Time, Contract, "Example_Bounty_Nyx_Hard", DefinitionId),
            new GameLogParser().Parse(Marker(ContractText, "Example_Bounty_Nyx_Hard", DefinitionIdText))?.Value);

    [Theory]
    [InlineData("not-a-guid", "Example_Bounty", DefinitionIdText, null, "Example_Bounty", DefinitionIdText)]
    [InlineData(ContractText, "Example Bounty", DefinitionIdText, ContractText, null, DefinitionIdText)]
    [InlineData(ContractText, "Example-Bounty", DefinitionIdText, ContractText, null, DefinitionIdText)]
    [InlineData(ContractText, "", DefinitionIdText, ContractText, null, DefinitionIdText)]
    [InlineData(ContractText, "Example_Bounty", "1234", ContractText, "Example_Bounty", null)]
    public void Parse_AnObjectiveMarkerWithAMalformedValue_DropsThatValue(
        string id, string definition, string definitionId, string? expectedId, string? expectedDefinition, string? expectedDefinitionId) =>
        Assert.Equal(
            new ObjectiveMarkedLine(
                Time,
                expectedId is null ? null : Guid.Parse(expectedId),
                expectedDefinition,
                expectedDefinitionId is null ? null : Guid.Parse(expectedDefinitionId)),
            new GameLogParser().Parse(Marker(id, definition, definitionId))?.Value);

    [Fact]
    public void Parse_AnObjectiveMarkersDefinition_IsAtMost80Characters()
    {
        Assert.Equal(new string('x', 80), (new GameLogParser().Parse(Marker(ContractText, new string('x', 80), DefinitionIdText))?.Value as ObjectiveMarkedLine)?.Definition);
        Assert.Null((new GameLogParser().Parse(Marker(ContractText, new string('x', 81), DefinitionIdText))?.Value as ObjectiveMarkedLine)?.Definition);
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void Parse_ALineWorthParsing_GivesItsEventTimeAndText(string message, int kind, string? text)
    {
        var parsed = new GameLogParser().Parse($"{Stamp} {message}");

        Assert.NotNull(parsed);
        Assert.Equal(((GameLogKind)kind, Time, text), (parsed.Value.Kind, parsed.Value.Time, GameLogLines.Value(parsed.Value)));
    }

    [Fact]
    public void Parse_AKindThatCarriesAValue_IsItsOwnCase()
    {
        Assert.IsType<JurisdictionEnteredLine>(new GameLogParser().Parse($"{Stamp} {Notification}\"Entered UEE Jurisdiction: \" [5] to queue.")?.Value);
        Assert.IsType<MarkerLine>(new GameLogParser().Parse($"{Stamp} [CSessionManager::OnClientSpawned] Spawned!")?.Value);
    }

    [Theory]
    [InlineData("BackupNameAttachment=\" Build(12ab) 01 Jan 26\"")]
    [InlineData("BackupNameAttachment=\" Build() 01 Jan 26\"")]
    [InlineData("[Notice] <SHUDEvent_OnNotification> Added notification \"Entered  Jurisdiction: \" [5] to queue.")]
    [InlineData("[Notice] <Player Selected Quantum Target - Local> x|Player has selected point  as their destination")]
    [InlineData("[Notice] <Player Selected Quantum Target - Local> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::OnPlayerSelectedQuantumTarget|Player has selected point 123456789012 as their destination, routing locally")]
    public void Parse_AValueThatIsNotWhatItShouldBe_KeepsNoText(string message) =>
        Assert.Null(ValueOf($"{Stamp} {message}"));

    [Fact]
    public void Parse_ANameWithAControlCharacterOrTooLong_KeepsNoText()
    {
        var tooLong = new string('x', 200);

        // Each is a jurisdiction line, so that the name is what is rejected and not the line.
        Assert.Equal(GameLogKind.JurisdictionEntered, new GameLogParser().Parse($"{Stamp} {Notification}\"Entered a\u001b[2Jb Jurisdiction: \"")?.Kind);
        Assert.Null(ValueOf($"{Stamp} {Notification}\"Entered a\u001b[2Jb Jurisdiction: \""));
        Assert.Null(ValueOf($"{Stamp} {Notification}\"Entered {tooLong} Jurisdiction: \""));
    }

    [Fact]
    public void Parse_ARouteLine_IsItsOwnCase_AndKeepsNoStartWithAControlCharacterOrTooLong()
    {
        Assert.IsType<RouteCalculatedLine>(new GameLogParser().Parse($"{Stamp} {Route}Somewhere Station for route to destination somewhere_station-001")?.Value);

        // Each is still a route line, so that the start is what is rejected and not the line.
        Assert.Equal(GameLogKind.RouteCalculated, new GameLogParser().Parse($"{Stamp} {Route}a\u001b[2Jb for route to destination x")?.Kind);
        Assert.Null(ValueOf($"{Stamp} {Route}a\u001b[2Jb for route to destination x"));
        Assert.Null(ValueOf($"{Stamp} {Route}{new string('x', 81)} for route to destination x"));
        Assert.Equal(new string('x', 80), ValueOf($"{Stamp} {Route}{new string('x', 80)} for route to destination x"));
    }

    private const string Notification = "[Notice] <SHUDEvent_OnNotification> Added notification ";

    private const string Route = "[Notice] <Calculate Route> [ItemNavigation] | NOT AUTH | SHIP_1[1]|CSCItemNavigation::CalculateRoute|Projected Start Location is ";

    private static string? ValueOf(string line) => new GameLogParser().Parse(line) is { } parsed ? GameLogLines.Value(parsed) : null;

    [Theory]
    [MemberData(nameof(Ignored))]
    public void Parse_ALineOfNoUse_GivesNothing(string message) =>
        Assert.Null(new GameLogParser().Parse($"{Stamp} {message}"));

    [Theory]
    [InlineData("[CSessionManager::OnClientSpawned] Spawned!")]
    [InlineData("<not a time> [CSessionManager::OnClientSpawned] Spawned!")]
    [InlineData("<2026-01-01T12:00:00.250Z")]
    [InlineData("")]
    public void Parse_ALineWithNoTime_GivesNothing(string line)
    {
        Assert.Null(new GameLogParser().Parse(line));
        Assert.Equal(ParsedLine.NoTime, new GameLogParser().Parse(line, out _));
    }

    [Fact]
    public void Parse_ALineOfNoKnownKind_IsUnrecognisedWithoutParsingItsTime()
    {
        // Its time is not a time, so that a parse would have made it a line without one.
        Assert.Equal(ParsedLine.Unrecognised, new GameLogParser().Parse("<not a time> [Notice] <Something Else> of no known kind", out _));
        Assert.Equal(ParsedLine.Unrecognised, new GameLogParser().Parse($"{Stamp} [Notice] <Something Else> of no known kind", out _));
    }

    [Fact]
    public void Parse_ALineWorthParsing_IsAnEvent()
    {
        Assert.Equal(ParsedLine.Event, new GameLogParser().Parse($"{Stamp} [CSessionManager::OnClientSpawned] Spawned!", out var found));
        Assert.Equal((GameLogKind.ClientSpawned, Time), (found.Kind, found.Time));
    }

    private const string ShopRequest =
        "[Notice] <CEntityComponentShopUIProvider::SendShopBuyRequest> Sending SShopBuyRequest - playerId[1234] shopId[5678] shopName[Example_Shop-Station_01] kioskId[9012] client_price[1234.500000] itemClassGUID[0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b] itemName[example_item_class_01] quantity[2]  [Team_CoreGameplayFeatures][Shops][UI]";

    private const string StandardRequest =
        "[Notice] <CEntityComponentShoppingProvider::SendStandardItemBuyRequest> Sending SShopBuyRequest - playerId[1234] shopId[5678] shopName[Example_Shop] kioskId[9012] client_price[50.000000] itemClassGUID[0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b] itemName[example_drink] quantity[1] currencyType[UEC] [Team_CoreGameplayFeatures][Shops][UI]";

    private static string ShopAnswer(string result, string type = "Buying") =>
        $"[Notice] <CEntityComponentShopUIProvider::RmShopFlowResponse> Received ShopFlowResponse - playerId[1234] shopId[5678] shopName[Example_Shop] kioskId[9012] kioskState[Open] result[{result}] type[{type}] [Team_CoreGameplayFeatures][Shops][UI]";

    private const string StandardAnswer =
        "[Notice] <CEntityComponentShoppingProvider::RmShopFlowResponse> Shop Flow Response - playerId[1234] result[Success] [Team_CoreGameplayFeatures][Shops][UI]";

    private const string ClaimRequest = "[Notice] <Claim request sent> Sending claim request [1] to server for something [Team_X][Insurance]";

    private static string ClaimResponse(string result) => $"[Notice] <RmTokenResponseClaim> Received claim response [1] from server, result: {result} [Team_X][Insurance]";

    /// <summary>A made-up line stamped the given seconds after <see cref="Time"/>.</summary>
    private static string At(double seconds, string message) =>
        $"<{Time.AddSeconds(seconds).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture)}> {message}";

    /// <summary>Feeds the lines to one parser, and gives what the last was and its event.</summary>
    private static (ParsedLine Parsed, GameLogEvent? Event) Last(params string[] lines)
    {
        var parser = new GameLogParser();
        var parsed = ParsedLine.Unrecognised;
        GameLogEvent found = default;
        foreach (var line in lines)
        {
            parsed = parser.Parse(line, out found);
        }

        return (parsed, parsed == ParsedLine.Event ? found : (GameLogEvent?)null);
    }

    [Fact]
    public void Parse_APurchaseConfirmed_GivesItsValuesAtTheAnswersTime()
    {
        var (parsed, found) = Last(At(0, ShopRequest), At(1, ShopAnswer("Success")));

        Assert.Equal(ParsedLine.Event, parsed);
        Assert.Equal(new PurchasedLine(Time.AddSeconds(1), "Example_Shop-Station_01", "example_item_class_01", 2, 1234.5m), found?.Value);
    }

    [Fact]
    public void Parse_AStandardItemPurchaseConfirmed_GivesItsValues() =>
        Assert.Equal(
            new PurchasedLine(Time.AddSeconds(2), "Example_Shop", "example_drink", 1, 50m),
            Last(At(0, StandardRequest), At(2, StandardAnswer)).Event?.Value);

    [Fact]
    public void Parse_ARequest_GivesNoEventOfItsOwn() =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, ShopRequest)));

    [Fact]
    public void Parse_AWaitingAnswerThenSuccess_ConfirmsThePurchase() =>
        Assert.IsType<PurchasedLine>(Last(At(0, ShopRequest), At(0, ShopAnswer("WaitingForPendingResult")), At(4, ShopAnswer("Success"))).Event?.Value);

    [Fact]
    public void Parse_ASalesAnswerBetween_LeavesThePurchaseHeld() =>
        Assert.IsType<PurchasedLine>(Last(At(0, ShopRequest), At(1, ShopAnswer("Success", "Selling")), At(2, ShopAnswer("Success"))).Event?.Value);

    [Theory]
    [InlineData("TransactionServiceError")]
    [InlineData("TimedOut")]
    [InlineData("")]
    public void Parse_AnAnswerThatFailed_GivesNoPurchase_AndEndsTheRequest(string result) =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, ShopRequest), At(1, ShopAnswer(result)), At(2, ShopAnswer("Success"))));

    [Fact]
    public void Parse_AnAnswerWithNoRequest_GivesNoPurchase() =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(1, ShopAnswer("Success"))));

    [Fact]
    public void Parse_AnAnswerTooLate_GivesNoPurchase() =>
        Assert.Null(Last(At(0, ShopRequest), At(GameLogParser.AnswerWindow.TotalSeconds + 1, ShopAnswer("Success"))).Event);

    [Fact]
    public void Parse_ARequestUnconfirmedThenAnother_GivesOnlyTheSecond() =>
        Assert.Equal(
            new PurchasedLine(Time.AddSeconds(6), "Example_Shop", "example_drink", 1, 50m),
            Last(At(0, ShopRequest), At(5, StandardRequest), At(6, StandardAnswer)).Event?.Value);

    [Fact]
    public void Parse_AfterReset_AnAnswerConfirmsNoEarlierRequest()
    {
        var parser = new GameLogParser();
        parser.Parse(At(0, ShopRequest), out _);
        parser.Parse(At(0, ClaimRequest), out _);
        parser.Reset();

        Assert.Equal(ParsedLine.NoEvent, parser.Parse(At(1, ShopAnswer("Success")), out _));
        Assert.Equal(ParsedLine.NoEvent, parser.Parse(At(1, ClaimResponse("Success")), out _));
    }

    [Fact]
    public void Parse_ARequestOlderThanTheRunsStart_IsNotHeld()
    {
        var parser = new GameLogParser();
        parser.Reset(Time.AddSeconds(1));
        parser.Parse(At(0, ShopRequest), out _);
        parser.Parse(At(0, ClaimRequest), out _);

        Assert.Equal(ParsedLine.NoEvent, parser.Parse(At(2, ShopAnswer("Success")), out _));
        Assert.Equal(ParsedLine.NoEvent, parser.Parse(At(2, ClaimResponse("Success")), out _));
    }

    [Fact]
    public void Parse_AnAnswerFromTheOtherProvider_LeavesThePurchaseHeld() =>
        Assert.Equal(
            new PurchasedLine(Time.AddSeconds(2), "Example_Shop", "example_drink", 1, 50m),
            Last(At(0, StandardRequest), At(1, ShopAnswer("TransactionServiceError")), At(2, StandardAnswer)).Event?.Value);

    [Theory]
    [InlineData("shopName[Example_Shop-Station_01]", "shopName[Example Shop]", "Shop")]
    [InlineData("shopName[Example_Shop-Station_01]", "shopName[]", "Shop")]
    [InlineData("itemName[example_item_class_01]", "itemName[example-item]", "Item")]
    [InlineData("quantity[2]", "quantity[0]", "Quantity")]
    [InlineData("quantity[2]", "quantity[-2]", "Quantity")]
    [InlineData("quantity[2]", "quantity[1234567890]", "Quantity")]
    [InlineData("client_price[1234.500000]", "client_price[-1.0]", "ClientPrice")]
    [InlineData("client_price[1234.500000]", "client_price[1e5]", "ClientPrice")]
    [InlineData("client_price[1234.500000]", "client_price[1,234.5]", "ClientPrice")]
    [InlineData("client_price[1234.500000]", "client_price[]", "ClientPrice")]
    public void Parse_APurchaseWithAMalformedValue_DropsThatValue(string valid, string malformed, string field)
    {
        var purchased = Assert.IsType<PurchasedLine>(Last(At(0, ShopRequest.Replace(valid, malformed, StringComparison.Ordinal)), At(1, ShopAnswer("Success"))).Event?.Value);
        var expected = new PurchasedLine(Time.AddSeconds(1), "Example_Shop-Station_01", "example_item_class_01", 2, 1234.5m);

        Assert.Equal(
            field switch
            {
                "Shop" => expected with { Shop = null },
                "Item" => expected with { Item = null },
                "Quantity" => expected with { Quantity = null },
                _ => expected with { ClientPrice = null },
            },
            purchased);
    }

    [Fact]
    public void Parse_APurchasesNamesLongerThan80Characters_AreDropped()
    {
        var line = ShopRequest
            .Replace("Example_Shop-Station_01", new string('s', 81), StringComparison.Ordinal)
            .Replace("example_item_class_01", new string('i', 81), StringComparison.Ordinal);
        var purchased = Assert.IsType<PurchasedLine>(Last(At(0, line), At(1, ShopAnswer("Success"))).Event?.Value);

        Assert.Equal((null, null), (purchased.Shop, purchased.Item));
    }

    [Fact]
    public void Parse_AClaimConfirmed_IsAClaimAtTheAnswersTime()
    {
        var (parsed, found) = Last(At(0, ClaimRequest), At(3, ClaimResponse("Success")));

        Assert.Equal(ParsedLine.Event, parsed);
        Assert.Equal((GameLogKind.Claimed, Time.AddSeconds(3)), (found?.Kind, found?.Time));
    }

    [Theory]
    [InlineData("Failure")]
    [InlineData("SuccessNot")]
    public void Parse_AClaimNotConfirmed_GivesNothing(string result) =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, ClaimRequest), At(1, ClaimResponse(result))));

    [Fact]
    public void Parse_AClaimAnswerWithNoRequestOrTooLate_GivesNothing()
    {
        Assert.Null(Last(At(1, ClaimResponse("Success"))).Event);
        Assert.Null(Last(At(0, ClaimRequest), At(GameLogParser.AnswerWindow.TotalSeconds + 1, ClaimResponse("Success"))).Event);
    }

    [Fact]
    public void Parse_ABlueprintReceived_GivesTheItemsDisplayName() =>
        Assert.Equal(
            new BlueprintReceivedLine(Time, "Example Item Name"),
            new GameLogParser().Parse($"{Stamp} {Notification}\"Received Blueprint: Example Item Name: \" [5] to queue. New queue size: 1, MissionId: [00000000-0000-0000-0000-000000000000], ObjectiveId: [] [Team_CoreGameplayFeatures][Missions][Comms]")?.Value);

    [Theory]
    [InlineData("Received Blueprint: a\u001b[2Jb: \" [5] to queue.")]
    [InlineData("Received Blueprint: : \" [5] to queue.")]
    [InlineData("Received Blueprint: Example Item Name\" [5] to queue.")]
    public void Parse_ABlueprintWithAMalformedName_KeepsNoName(string text) =>
        Assert.Equal(new BlueprintReceivedLine(Time, null), new GameLogParser().Parse($"{Stamp} {Notification}\"{text}")?.Value);

    private const string PlayerId = "200000000123";

    private const string OtherId = "200000000456";

    private const string LoginLine =
        "[Notice] <AccountLoginCharacterStatus_Character> Character: createdAt 1 - updatedAt 2 - geid " + PlayerId + " - accountId 3 - name Madeuphandle - state STATE_CURRENT [Team_GameServices][Login]";

    private static string Destroyed(string owner, string killer, string shipClass = "EXMP_Example_Ship", string reason = "Combat") =>
        $"[Notice] <Vehicle Destroyed> Vehicle 'EXMP_Example_Ship_123' [123] class '{shipClass}' (owner player [{owner}], driver [{owner}]) destroyed: reason [{reason}] level [0] -> [2] flags [0] killer 'Madeupkiller' [{killer}] authority [1] [Team_VehicleFeatures][Vehicle]";

    [Fact]
    public void Parse_ThePlayersOwnShipDestroyed_IsAShipLost()
    {
        var (parsed, found) = Last(At(0, LoginLine), At(5, Destroyed(PlayerId, OtherId)));

        Assert.Equal(ParsedLine.Event, parsed);
        Assert.Equal(new ShipLostLine(Time.AddSeconds(5), "EXMP_Example_Ship", "Combat"), found?.Value);
    }

    [Fact]
    public void Parse_ThePlayersOwnShipDestroyedByThePlayer_IsAShipLostAndNeverAKill() =>
        Assert.Equal(
            new ShipLostLine(Time.AddSeconds(5), "EXMP_Example_Ship", "SelfDestruct"),
            Last(At(0, LoginLine), At(5, Destroyed(PlayerId, PlayerId, reason: "SelfDestruct"))).Event?.Value);

    [Fact]
    public void Parse_AShipThePlayerDestroyed_IsAKill() =>
        Assert.Equal(
            new ShipKilledLine(Time.AddSeconds(5), "EXMP_Example_Ship", "Combat"),
            Last(At(0, LoginLine), At(5, Destroyed(OtherId, PlayerId))).Event?.Value);

    [Theory]
    [InlineData(OtherId, OtherId)]
    [InlineData("0", "0")]
    [InlineData("0", OtherId)]
    public void Parse_AnotherShipDestroyedByAnother_GivesNoEvent(string owner, string killer) =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, LoginLine), At(5, Destroyed(owner, killer))));

    [Fact]
    public void Parse_AShipDestroyedBeforeTheLoginLine_GivesNoEvent() =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(5, Destroyed(PlayerId, OtherId))));

    [Fact]
    public void Parse_TheLoginLine_GivesNoEventOfItsOwn() =>
        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, LoginLine)));

    [Theory]
    [InlineData("geid  - accountId")]
    [InlineData("geid 0 - accountId")]
    [InlineData("geid abc - accountId")]
    public void Parse_ALoginLineWithNoPlayerId_MatchesNoShip(string geid)
    {
        var login = LoginLine.Replace($"geid {PlayerId} - accountId", geid, StringComparison.Ordinal);

        Assert.Null(Last(At(0, login), At(5, Destroyed("0", "0"))).Event);
        Assert.Null(Last(At(0, login), At(5, Destroyed(PlayerId, PlayerId))).Event);
    }

    [Fact]
    public void Parse_AfterReset_ThePlayersIdIsForgotten()
    {
        var parser = new GameLogParser();
        parser.Parse(At(0, LoginLine), out _);
        parser.Reset(Time.AddSeconds(1));

        Assert.Equal(ParsedLine.NoEvent, parser.Parse(At(5, Destroyed(PlayerId, OtherId)), out _));
    }

    [Fact]
    public void Parse_ALoginLineOlderThanTheRunsStart_IsStillTaken()
    {
        var parser = new GameLogParser();
        parser.Reset(Time.AddSeconds(1));
        parser.Parse(At(0, LoginLine), out _);

        Assert.Equal(ParsedLine.Event, parser.Parse(At(5, Destroyed(PlayerId, OtherId)), out _));
    }

    [Fact]
    public void Parse_ALaterLoginLineWithNoId_KeepsThePlayersId()
    {
        var malformed = LoginLine.Replace($"geid {PlayerId} -", "geid x -", StringComparison.Ordinal);

        Assert.IsType<ShipLostLine>(Last(At(0, LoginLine), At(1, malformed), At(5, Destroyed(PlayerId, OtherId))).Event?.Value);
    }

    [Fact]
    public void Parse_AShipDestroyedShortOfLevel2_GivesNoEvent() =>
        Assert.Equal(
            (ParsedLine.NoEvent, null),
            Last(At(0, LoginLine), At(5, Destroyed(PlayerId, OtherId).Replace("level [0] -> [2]", "level [0] -> [1]", StringComparison.Ordinal))));

    [Fact]
    public void Parse_AKillersNameHoldingThePlayersId_IsNoKill()
    {
        var line = Destroyed(OtherId, OtherId).Replace("killer 'Madeupkiller'", $"killer 'Mad' [{PlayerId}] eup'", StringComparison.Ordinal);

        Assert.Equal((ParsedLine.NoEvent, null), Last(At(0, LoginLine), At(5, line)));
    }

    [Theory]
    [InlineData("EXMP Example", "Combat", null, "Combat")]
    [InlineData("EXMP-Example", "Combat", null, "Combat")]
    [InlineData("EXMP_Example_Ship", "Combat_1", "EXMP_Example_Ship", null)]
    [InlineData("EXMP_Example_Ship", "", "EXMP_Example_Ship", null)]
    public void Parse_AShipDestroyedWithAMalformedValue_DropsThatValue(string shipClass, string reason, string? expectedClass, string? expectedReason) =>
        Assert.Equal(
            new ShipLostLine(Time.AddSeconds(5), expectedClass, expectedReason),
            Last(At(0, LoginLine), At(5, Destroyed(PlayerId, OtherId, shipClass, reason))).Event?.Value);

    [Fact]
    public void Parse_AShipDestroyedsEvents_HoldNoIdOrName()
    {
        foreach (var line in new[] { Destroyed(PlayerId, OtherId), Destroyed(OtherId, PlayerId) })
        {
            var text = Last(At(0, LoginLine), At(5, line)).Event?.Value?.ToString() ?? throw new InvalidOperationException("No event.");

            foreach (var secret in new[] { PlayerId, OtherId, "Madeup", "EXMP_Example_Ship_123", "[123]" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Parse_AMessageThatCamePastItsTeamSuffix_StillMatches()
    {
        var parsed = new GameLogParser().Parse($"{Stamp} [Notice] <Join PU> a new field first [Team_A][Team_B] and more");

        Assert.Equal(GameLogKind.JoinedServer, parsed?.Kind);
    }
}
