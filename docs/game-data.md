# The Game's Data

What the game's archive, `Data.p4k`, holds about ships, their components and items, so that the crew member's store (#367) is designed from what the archive gives, and a community service (#371) is asked only for what it lacks. The places are in `docs/locations.md`. Blueprints, mission givers, reputation, mining and refining are #373's to add here.

This is #372's probe of LIVE 4.10 (`sc-alpha-4.10.0`, 4.10.201.48085, build 13220821), the build #167 probed for the places. It read the archive with the repo's own readers (`P4kArchive`, `DataForgeDatabase`, `GlobalIni`), from throwaway code that is not committed. What it found stays as ADR 0018 has the places: read on the player's PC, never committed, never shipped. Names below are a few examples of the game's own.

## What the Probe Showed

- **Ships and items are one kind of record**: `EntityClassDefinition` in the DataForge database (`docs/locations.md` "The DataForge Database"), 30,083 of them. Each has an array `Components` of pointers to parameter structs, and what a record is depends on which of them it holds.
- **An item** is a record with `SAttachableComponentParams`: 26,901 of them, from ships to helmets, doors and food.
- **A ship or vehicle** is a record with `VehicleComponentParams` as well: 1,111 of them (1,064 under `entities/spaceships/`, 7 under `salvagable/`, 40 under `groundvehicles/`).
- **The stock loadout, every component's stats, the cargo grids and the fuel tanks are in the database**, unencrypted. The display names, and an item's class, are in `global.ini`.
- **Prices, what a shop sells, and a port's largest size are not readable**: shops are set by the game's servers, and the files that might hold the rest are encrypted ("What Is Not There").
- **The game's names join exactly**: `Game.log`'s purchase line names a record by its GUID and its name ("How the Game's Names Join").
- **Extracting every ship and item takes about 3.2 s**, a third of it the archive's directory and the database, which the places read already ("A Measure of the Whole").

## Ships

### Where a Ship Is

A ship is an `EntityClassDefinition` record, such as `EntityClassDefinition.ANVL_Asgard` (`libs/foundry/records/entities/spaceships/anvl_asgard.xml`). Its parts:

| What | Where | Example (the Asgard) |
|---|---|---|
| Its name | `VehicleComponentParams.vehicleName`, a `global.ini` key | `@vehicle_NameANVL_Asgard`: "Anvil Asgard" |
| Its description | `VehicleComponentParams.vehicleDescription`, a key; the text opens with "Manufacturer:" and "Focus:" lines | `@vehicle_DescANVL_Asgard` |
| Its career and role | `vehicleCareer` and `vehicleRole`, keys, with references to `VehicleCareer` (11 records) and `VehicleRole` (61) | "Combat", "Drop Ship" |
| Its manufacturer | `VehicleComponentParams.manufacturer`, a reference to an `SCItemManufacturer` record, whose `Localization.Name` is a key | `SCItemManufacturer.ANVL`, `@manufacturer_NameANVL` |
| Its crew | `crewSize`, an `int32` | 2 |
| Its kind | `SAttachableComponentParams.AttachDef`: `Type` `NOITEM_Vehicle`, `SubType` `Vehicle_Spaceship` or `Vehicle_GroundVehicle` | |
| Its stock loadout | `SEntityComponentDefaultLoadoutParams.loadout` ("The Stock Loadout") | 154 entries, nested |
| Its claim | `StaticEntityClassData`'s `SEntityInsuranceProperties.shipInsuranceParams` ("The Claim") | |

### Which Record Is the Player's Ship

The 1,111 vehicle records hold 305 name keys. Most of the rest are copies of a ship for the game's own use: AI crews (`_PU_AI_CIV`, `_PU_AI_CRIM`), templates, unmanned and derelict copies, events (`_BIS2950`, `_Fleetweek`) and showroom displays. No field the probe found marks the one a player owns. So:

- **By the class name the game sends**, the record is exact: it is the record's name ("How the Game's Names Join").
- **By display name** ("a stock Idris"), several records answer. Dropping the records whose names end in a variant's suffix leaves 297 records with 248 names, and the rest are mostly event paints of one ship. Which rule the store takes is #367's.

### Cargo, Fuel and the Quantum Drive

Each is found through the stock loadout, as the item in a port, and read from that item's record:

- **Cargo space**: an item of `Type` `CargoGrid` has `SCItemInventoryContainerComponentParams.containerParams`, a reference to an `InventoryContainer` whose `interiorDimensions` (a `Vec3`, in metres) hold cells of 1.25 m, one SCU each. The Asgard's grid is 6.25 × 11.25 × 5 m, 5 × 9 × 4 cells: 180 SCU. A ship's cargo is the sum over its grids. The sums match the published figures for the Asgard (180), the Cutlass Black (46) and the Polaris (576).
- **An ore hold** is not a cargo grid: the Prospector's are four `Container` items (`Cargo_ShipMining_Pod_Prospector`) whose `ResourceContainer` holds 8 SCU of `InertMaterials` each.
- **Fuel tanks**: an item of `Type` `QuantumFuelTank` or `FuelTank` has `ResourceContainer.capacity`, an `SStandardCargoUnit` in SCU, holding `ResourceType.QuantumFuel` or `ResourceType.PlasmaFuel` (hydrogen). The Asgard's are 7.7 SCU of quantum fuel and 15.6 of hydrogen.
- **The quantum drive** is the item in the port `hardpoint_quantum_drive` (the Asgard's is `QDRV_TARS_S02_Odyssey_SCItem`, size 2). Its stats are under "A Component's Stats".

### The Stock Loadout

`SEntityComponentDefaultLoadoutParams.loadout` points to an `SItemPortLoadoutManualParams` on 1,103 of the 1,111 vehicles. Its `entries` are `SItemPortLoadoutEntryParams`:

- **`itemPortName`**: the port, such as `hardpoint_shield_generator_left`.
- **The item**, one of two ways: `entityClassName`, a record's name without its struct (`SHLD_GODI_S02_FullStop_SCItem`), or `entityClassReference`, a reference to the record.
- **`loadout`**: a nested loadout for the item's own ports, such as a turret's guns or a dashboard's screens. Where it is null, the item's own `SEntityComponentDefaultLoadoutParams` gives them.

Flattened that way, the 1,111 vehicles hold 162,024 entries, 14,298 of them empty ports. 363 entries, in 37 vehicles, name a record the database lacks: dashboards and turrets of the Bengal and the Javelin, and test guns, none on a ship a player flies. The other 8 vehicles, all templates and derelict Cutlasses, point to an `SItemPortLoadoutXMLParams`: a file under `Data\Scripts\Loadouts`, which is encrypted.

A port's size is known only through what fills it: the item's `AttachDef.Size`. The port's own smallest and largest size are in the ship's implementation file, which is encrypted ("What Is Not There"). The ship's `SItemPortContainerComponentParams` lists only its controllers' ports.

### The Claim

- **Per ship**, `shipInsuranceParams` holds `baseWaitTimeMinutes` (a `single`), `mandatoryWaitTimeMinutes` (a `single`) and `baseExpeditingFee` (a `uint32`, in aUEC): the Asgard's are 17, 4.25 and 9,430.
- **For every claim**, the record `ItemRecoveryConfigurationParams.GlobalItemRecovery` holds `economyParams`: `claimCostMultiplier` 0.003 and `maxExpeditedClaimCostMultiplier` 0.0003, among others. They multiply a value the record doesn't name, most likely the ship's price, which the archive doesn't hold. So the claim's price is not given ("What Is Not There").

## Items and Components

### Where an Item Is

An item is an `EntityClassDefinition` with `SAttachableComponentParams`, whose `AttachDef` (`SItemDefinition`) gives:

| Field | Type | What it holds |
|---|---|---|
| `Type` | string | The kind: `PowerPlant`, `Shield`, `Cooler`, `QuantumDrive`, `Radar`, `FuelTank`, `QuantumFuelTank`, `WeaponGun`, `Missile`, `Char_Armor_Helmet` and so on |
| `SubType` | string | A finer kind: `Power`, `QuantumFuel`, `Vehicle_Spaceship` |
| `Size` | `int32` | The size, 0 upwards |
| `Grade` | `int32` | 1 to 4, which the description calls A to D |
| `Manufacturer` | reference | An `SCItemManufacturer` record |
| `Localization.Name` | locale | The display name's key, `@item_NamePOWR_AEGS_S02_Maelstrom_SCItem`: "Maelstrom" |
| `Localization.Description` | locale | The description's key, whose text opens with lines such as "Item Type: Power Plant", "Size: 2", "Grade: C" and "Class: Military" |

The ship components, by `Type`:

| Type | Records | With a name | With a class in the description |
|---|---|---|---|
| `PowerPlant` | 94 | 84 | 80 |
| `Shield` | 73 | 67 | 63 |
| `Cooler` | 84 | 77 | 75 |
| `QuantumDrive` | 63 | 58 | 56 |
| `JumpDrive` | 12 | 5 | 3 |
| `Radar` | 80 | 65 | 62 |
| `FuelTank` | 191 | 184 | 0 |
| `QuantumFuelTank` | 157 | 156 | 0 |
| `WeaponGun` | 207 | 198 | 0 |
| `Missile` | 68 | 66 | 0 |

A record without a name is a ship's own fixed part or a test item. 8,640 of the 26,901 items have none, or a placeholder.

### The Class and the Grade

- **The class** (Civilian, Competition, Industrial, Military or Stealth) is in no field. It is only a line of the description's text, `Class: Military`, on the components that have one. Weapons and missiles have none.
- **The grade** is `AttachDef.Grade`, 1 to 4, which the description gives as A to D. A few grade-1 components say "Bespoke" instead, and 2 coolers' text disagrees with their field. So the field is the grade, and the text is shown only as the game words it.

### A Component's Stats

Each is in the item's own `Components`:

| Stat | Where | Unit | Example |
|---|---|---|---|
| A shield's health | `SCItemShieldGeneratorParams.MaxShieldHealth` | points | FullStop: 10,560 |
| A shield's regeneration | `SCItemShieldGeneratorParams.MaxShieldRegen` | points a second | FullStop: 2,006 |
| A shield's delays | `DownedRegenDelay`, `DamagedRegenDelay` | seconds | 12.7, 6.33 |
| A shield's resistance and absorption | `ShieldResistance`, `ShieldAbsorption`: six `Min` and `Max` pairs, one per damage type | ratios | |
| A power plant's output | `ItemResourceComponentParams.states[]`, the `Online` state's `ItemResourceDeltaGeneration` of `Power`, an `SPowerSegmentResourceUnit` | power segments | Maelstrom: 20 |
| A cooler's cooling | the `Online` state's `ItemResourceDeltaConversion`: `Power` in, `Coolant` out | segments in, units out | Arctic: 4 in, 46 out |
| What a component draws | each state's `ItemResourceDeltaConsumption` of `Power` | power segments | Odyssey: 3 while travelling |
| A quantum drive's speed | `SCItemQuantumDriveParams.params.driveSpeed` | metres a second | Odyssey: 238,314,300 |
| A quantum drive's spool and cooldown | `params.spoolUpTime`, `params.cooldownTime` | seconds | 6.9, 14.3 |
| A quantum drive's fuel use | `SCItemQuantumDriveParams.quantumFuelRequirement`, and the `Travelling` state's consumption of `QuantumFuel` (an `SMicroResourceUnit`, with an `ItemResourceDynamicAmountQuantumTravelFuel` override that has no fields) | the requirement's not stated; the consumption in micro-units a second | 0.0109; 22 |
| Heat | `SEntityPhysicsControllerParams.temperature`: the overheat, warning and recovery temperatures, and each state's `baselineTemperatureChange`; each state's EM and IR `nominalSignature` | kelvin; signature | Maelstrom: overheat at 423 K, EM 9,900 |

A ship's figure is the sum over its ports: the Asgard's four FullStops give 42,240 points, regenerating at 8,024 a second, and its two Maelstroms 40 segments. The comparison of two ships or components is worked out in code from these.

### Sold or Crafted

- **Whether a shop sells an item is not in a readable file.** `SCItemPurchasableParams` is on 10,993 items, 89 of the 94 power plants among them, so it says only that an item can be shown in a shop.
- **Whether a blueprint makes it is**: 1,635 `CraftingBlueprintRecord` records, 1,633 of which name the item they make in `blueprint.processSpecificData` (`CraftingProcess_Creation.entityClass`). They make 75 power plants, 74 coolers, 62 shields and 57 quantum drives, across every class and grades A to D. So a blueprint doesn't mean that an item is only crafted. The recipes, and who gives the blueprints, are #373's.

## How the Game's Names Join

- **`Game.log`'s purchase line** (`docs/game-log.md` "Lines Found, Not Parsed") names `itemClassGUID[…]`, which is the record's GUID, and `itemName[…]`, which is the record's name without `EntityClassDefinition.`, compared without case. In the developer's logs, every purchase line but one named a record both ways, the same record each time, ships among them. The probe only counted them, and read out no line.
- **`vehicle.state.class_name`** (`docs/telemetry.md`) is the ship's class, the same form of name as the purchase line's ships. It was not checked against the stream, which only the ledger holds.
- **A ship to its components**: the stock loadout's entries, by port ("The Stock Loadout").
- **A component to its stats**: its own record's `Components` ("A Component's Stats").
- **A name to its text**: `global.ini`, as for the places.

## What Is Not There

Each stays "not given" in `docs/crew-member.md` "The Facts and Their Sources", or goes to another source:

- **Prices, and which shop sells an item**: set by the game's servers. `Data\Scripts\ShopInventories\` holds 120 files named for shops, Port Olisar's among them, which left the game years ago, and they are encrypted. These are #371's.
- **The claim's price**: only the multiplier is there. The ledger may give it, as the debit after a claim, once `Game.log`'s claim line is read (#370).
- **A port's largest size**, and so what else fits: in each ship's `Data\Scripts\Entities\Vehicles\Implementations\Xml\<ship>.xml`, which is encrypted. Whether the app should read encrypted entries is #375. The reader also misses that they are encrypted (#374).
- **The quantum fuel a jump takes**: the drive's fields are there, but their units and how they turn into fuel over a distance are not stated. The fuel a leg takes stays the ledger's (`docs/ledger.md` "The Fuel a Leg Usually Takes"), which has quantum fuel only from 5.0's stream (#376).
- **Heat as one figure**: the archive gives the temperatures and the rate of change per state, not a single "runs hotter" number. Which of them a comparison uses is #376.
- **Which record is the player's version of a ship**, when asked by name ("Which Record Is the Player's Ship").

## A Measure of the Whole

- **Counts**: 1,111 vehicles (about 250 names a player may own), 26,901 items, of which 754 are the core components (power plants, shields, coolers, quantum and jump drives, radars and fuel tanks), 696 of them named.
- **Time**, from a Release build on LIVE, each from opening the archive: every item with its stats 1.8 s, and every vehicle with its loadout flattened 2.4 s. The archive's directory and the database took 0.9 to 1.1 s of each, which the places' extraction spends already (about 1.2 s in `docs/locations.md` "What the Probe Showed"); the items took 0.7 s more and the vehicles 1.5 s. Read once for both, that is about 3.2 s. The probe peaked at 0.85 GB, since it kept the archive's 1,399,137 directory entries as objects, which the places command does not.
- **Size**, as tab-separated text: all 26,901 items with their stats 5.6 MB; the 1,111 vehicles' summaries 0.5 MB, and their flattened loadouts 14.8 MB. Kept to the 297 ships without a variant's suffix and the 754 core components, the loadouts are 37,347 rows, 3.1 MB, of which 2,879 rows are core components.
