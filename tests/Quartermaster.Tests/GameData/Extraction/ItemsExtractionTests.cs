using Quartermaster.GameData.Extraction;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>The items' extraction, and the ships' sums of their stock components, over a made-up DataForge database (DEV-7).</summary>
public sealed class ItemsExtractionTests
{
    private readonly TestShips _test = new();
    private readonly Guid _maker;

    public ItemsExtractionTests() => _maker = _test.Manufacturer("GODI", "Gorgon Defender Industries");

    private (ShipsResult Ships, ItemsResult Items) Build()
    {
        var (records, names) = _test.Build();
        var reader = new ItemReader();
        var stock = new HashSet<Guid>();
        var crafted = new HashSet<Guid>();
        var ships = ShipsExtraction.Build(records, names, reader, stock);
        BlueprintsExtraction.Build(records, names, crafted);
        return (ships, ItemsExtraction.Build(records, names, reader, stock, crafted));
    }

    private ExtractedItem Only() => Assert.Single(Build().Items.Items);

    [Fact]
    public void Build_AShopsItem_GetsItsNameTypeSizeAndMaker()
    {
        _test.NamedItem("Helmet_A", "Char_Armor_Helmet", "Morningstar Helmet", size: 0, maker: _maker, purchasable: true);

        var item = Only();

        Assert.Equal(("Helmet_A", "Morningstar Helmet", "Char_Armor_Helmet", 0, "Gorgon Defender Industries"), (item.Record, item.Name, item.Type, item.Size, item.Manufacturer));

        // Not a component, so no grade, whatever the record gives, and no stats.
        Assert.Null(item.Grade);
        Assert.Null(item.Component);
    }

    [Fact]
    public void Build_TheItemsKept_AreThoseAShopSellsABlueprintMakesOrAStockLoadoutHolds()
    {
        _test.NamedItem("Sold", "Misc", "Sold", purchasable: true);
        _test.Blueprint("BP_Made", _test.NamedItem("Made", "Misc", "Made"));
        _test.Blueprint("BP_Refined", _test.NamedItem("Refined", "Misc", "Refined"), creation: false);
        var fitted = _test.NamedItem("Fitted", "Misc", "Fitted");
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(fitted)]);
        _test.NamedItem("Nowhere", "Misc", "Nowhere");
        _test.NamedItem("Unnamed", "Misc", null, purchasable: true);

        Assert.Equal(["Sold", "Made", "Fitted"], Build().Items.Items.Select(i => i.Record));
    }

    [Theory]
    [InlineData(1, "A")]
    [InlineData(3, "C")]
    [InlineData(4, "D")]
    [InlineData(0, null)]
    [InlineData(5, null)]
    public void Build_AComponentsGrade_IsALetterFromOne(int grade, string? letter)
    {
        _test.NamedItem("SHLD_Test", "Shield", "Test", grade: grade, purchasable: true);

        Assert.Equal(letter, Only().Grade);
    }

    [Theory]
    [InlineData("Item Type: Shield\\nClass: Military\\nSize: 2", "Military")]
    [InlineData("Item Type: Cooler\\n  Class: stealth", "Stealth")]
    [InlineData("Class: Military", "Military")]
    [InlineData("Item Type: Shield\\nClass: Bespoke", null)]
    [InlineData("A shield of no class.", null)]
    public void Build_AnItemsClass_IsItsDescriptionsClassLine(string description, string? itemClass)
    {
        _test.NamedItem("SHLD_Test", "Shield", "Test", description: description, purchasable: true);

        Assert.Equal(itemClass, Only().Class);
    }

    [Fact]
    public void Build_APowerPlant_GetsTheSegmentsItsOnlineStateGenerates()
    {
        _test.NamedItem("POWR_Test", "PowerPlant", "Test", purchasable: true,
            parts: _test.Online((true, "Power", _test.Segments(20)), (false, "Coolant", _test.StandardUnits(1.5f))));

        var component = Only().Component!;

        Assert.Equal(20, component.PowerSegments);
        Assert.Null(component.PowerDrawSegments);
        Assert.Null(component.CoolantUnits);
    }

    [Fact]
    public void Build_AShield_GetsItsDrawHealthRegenAndDelays()
    {
        _test.NamedItem("SHLD_Test", "Shield", "Test", purchasable: true,
            parts: [_test.Online((false, "Power", _test.Segments(4))), _test.Shield(10560f, 2006f, 12.7f, 6.33f)]);

        var component = Only().Component!;

        Assert.Equal((4.0, 10560.0, 2006.0, 12.7, 6.33), (component.PowerDrawSegments, component.ShieldPoints, component.ShieldRegenPointsPerSecond, component.ShieldDownedDelaySeconds, component.ShieldDamagedDelaySeconds));
    }

    [Fact]
    public void Build_ACooler_GetsTheCoolantItGeneratesInEitherUnit()
    {
        _test.NamedItem("COOL_Standard", "Cooler", "Standard", purchasable: true, parts: _test.Online((true, "Coolant", _test.StandardUnits(35.2f))));
        _test.NamedItem("COOL_Micro", "Cooler", "Micro", purchasable: true, parts: _test.Online((true, "Coolant", _test.MicroUnits(46_000_000))));

        Assert.Equal([35.2, 46.0], Build().Items.Items.Select(i => i.Component!.CoolantUnits));
    }

    [Fact]
    public void Build_AQuantumDrive_GetsItsSpeedInKilometresASecondSpoolAndCooldown()
    {
        _test.NamedItem("QDRV_Test", "QuantumDrive", "Test", purchasable: true, parts: _test.Drive(238314300f, 6.9f, 14.3f));

        var component = Only().Component!;

        Assert.Equal((238314.3, 6.9, 14.3), (component.QuantumSpeedKmPerSecond, component.SpoolSeconds, component.CooldownSeconds));
    }

    [Fact]
    public void Build_ATank_GetsItsCapacityAndAnotherItemNone()
    {
        _test.NamedItem("QTNK_Test", "QuantumFuelTank", "Tank", purchasable: true, parts: _test.Capacity(1.1f));
        _test.NamedItem("COOL_Test", "Cooler", "Cooler", purchasable: true, parts: _test.Capacity(2f));

        Assert.Equal([1.1, null], Build().Items.Items.Select(i => i.Component!.CapacityScu));
    }

    [Fact]
    public void Build_AShipsSums_AreItsStockComponents()
    {
        var shield = _test.NamedItem("SHLD_Test", "Shield", "Shield", parts: _test.Shield(6000f, 300f, 8f, 4f));
        var plant = _test.NamedItem("POWR_Test", "PowerPlant", "Plant", parts: _test.Online((true, "Power", _test.Segments(20))));
        var cooler = _test.NamedItem("COOL_Test", "Cooler", "Cooler", parts: _test.Online((true, "Coolant", _test.StandardUnits(17.6f))));
        var drive = _test.NamedItem("QDRV_Test", "QuantumDrive", "Drive", parts: _test.Drive(283500000f, 5f, 10f));
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(shield), new(shield), new(plant), new(cooler), new(cooler), new(drive)]);

        var (ships, items) = Build();
        var ship = Assert.Single(ships.Ships);

        Assert.Equal((12000.0, 600.0, 20.0, 35.2, 283.5 * 1000), (ship.ShieldPoints, ship.ShieldRegenPointsPerSecond, ship.PowerSegments, ship.CoolantUnits, ship.QuantumSpeedKmPerSecond));
        Assert.Equal(4, items.Items.Count);
    }

    [Fact]
    public void Build_AShipWithoutComponents_HasNoSums()
    {
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker);

        var ship = Assert.Single(Build().Ships.Ships);

        Assert.Equal((null, null, null, null, null), (ship.ShieldPoints, ship.ShieldRegenPointsPerSecond, ship.PowerSegments, ship.CoolantUnits, ship.QuantumSpeedKmPerSecond));
    }

    [Fact]
    public void Build_AnItemItCantRead_IsCountedAndKeepsNoShipOut()
    {
        var changed = _test.NamedItem("SHLD_Changed", "Shield", "Changed", parts: _test.ChangedShield());
        var tank = _test.Tank("HTNK_Test", "FuelTank", 7.8f);
        _test.Ship("ANVL_Asgard", "Anvil Asgard", _maker, loadout: [new(changed), new(tank)]);
        _test.NamedItem("Door_Changed", "Door", "Door", parts: _test.ChangedShield());

        var (ships, items) = Build();
        var ship = Assert.Single(ships.Ships);

        Assert.Equal((7.8, null, 0), (ship.HydrogenScu, ship.ShieldPoints, ships.UnreadableRecords));
        Assert.Equal(["HTNK_Test"], ship.Loadout);

        // The door, which nothing sells, makes or fits, is not counted.
        Assert.Equal(1, items.UnreadableRecords);
    }

    [Fact]
    public void MakerName_AMakerWithoutAName_IsNull()
    {
        var unnamed = _test.Manufacturer("NONE", "<= PLACEHOLDER =>");
        _test.NamedItem("Helmet_A", "Char_Armor_Helmet", "Helmet", maker: unnamed, purchasable: true);

        Assert.Null(Only().Manufacturer);
    }
}
