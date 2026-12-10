# The Game's Data

What the game's archive, `Data.p4k`, holds about ships, their components and items, blueprints, contracts with their factions and reputation, mining and refining, so that the crew member's store (#367) is designed from what the archive gives, and a community service is asked only for what it lacks (`docs/security/cloud-services.md` "The Price Download"). The places are in `docs/locations.md`.

These are #372's and #373's probes of LIVE 4.10 (`sc-alpha-4.10.0`, 4.10.201.48085, build 13220821), the build #167 probed for the places. They read the archive with the repo's own readers (`P4kArchive`, `DataForgeDatabase`, `GlobalIni`), from throwaway code that is not committed. What they found stays as the places are (`docs/locations.md` "The Store"): read on the player's PC, never committed, never shipped. Names below are a few examples of the game's own. Where the developer's logs were checked against the archive, the probe only counted the lines, and read out none.

## What the Probe Showed

- **Ships and items are one kind of record**: `EntityClassDefinition` in the DataForge database (`docs/locations.md` "The DataForge Database"), 30,083 of them. Each has an array `Components` of pointers to parameter structs, and what a record is depends on which of them it holds.
- **An item** is a record with `SAttachableComponentParams`: 26,901 of them, from ships to helmets, doors and food.
- **A ship or vehicle** is a record with `VehicleComponentParams` as well: 1,111 of them (1,064 under `entities/spaceships/`, 7 under `salvagable/`, 40 under `groundvehicles/`).
- **The stock loadout, every component's stats, the cargo grids and the fuel tanks are in the database**, unencrypted. The display names, and an item's class, are in `global.ini`.
- **Prices, what a shop sells, and a port's largest size are not readable**: shops are set by the game's servers, and the files that might hold the rest are encrypted, which the app never reads (GAME-18, "What Is Not There").
- **A blueprint's recipe is in the database**: its materials in SCU, their least quality and the time it takes. 694 of the 1,635 blueprints are a contract's reward, and the contract names its faction, the standings it is offered at and where ("Blueprints").
- **Contracts, factions and reputation are in the database**: each contract's faction, the standings it needs, the reputation it gives, and the area where it is offered, as the store of places' own records. Each standing's name and the reputation it needs are there too ("Contracts, Factions and Reputation").
- **Where a resource is found is partly there**: which rocks each planet, moon, belt and Lagrange field may hold, and what each rock is made of. How likely a rock is can be compared within a place but not across places, and what spawns is the game's servers' ("Mining").
- **Refining gives only names**: the nine methods, with "High Yield // Low Cost // Slowest" as text, and no yield or time ("Refining").
- **The game's names join exactly**: `Game.log`'s purchase line names a record by its GUID and its name, its blueprint line an item by its display name, and its contract marker a contract by its name and its ID ("How the Game's Names Join").
- **Extracting every ship and item takes about 3.2 s**, a third of it the archive's directory and the database, which the places read already. Blueprints, contracts, reputation and mining add under 0.1 s each to the database ("A Measure of the Whole").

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
- **By display name** ("a stock Idris"), several records answer. Dropping the records whose names end in a variant's suffix leaves 297 records with 248 names, and the rest are mostly event paints of one ship. The store's rule is in `docs/crew-member-store.md` "The Tables", and the records kept in `docs/universe-store.md` "Ships".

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
- **Whether a blueprint makes it is**: 1,635 `CraftingBlueprintRecord` records, 1,633 of which name the item they make in `blueprint.processSpecificData` (`CraftingProcess_Creation.entityClass`). They make 75 power plants, 74 coolers, 62 shields and 57 quantum drives, across every class and grades A to D. So a blueprint doesn't mean that an item is only crafted. The recipes, and who gives the blueprints, are under "Blueprints".

## Blueprints

### A Recipe

A blueprint is a `CraftingBlueprintRecord`, such as `BP_CRAFT_POWR_JUST_S00_Jennet_SCItem`, whose `blueprint` points to a `CraftingBlueprint`:

| What | Where | Example (the Jennet) |
|---|---|---|
| The item it makes | `processSpecificData`, a `CraftingProcess_Creation` whose `entityClass` is the item's record | `POWR_JUST_S00_Jennet_SCItem` |
| Its name | the item's (`blueprintName` is a placeholder on every blueprint) | "Jennet" |
| Its category | `category`, a `BlueprintCategoryRecord` | `VehicleComponentS0` |
| The time it takes | `tiers[0].recipe.costs.craftTime`, a `TimeValue_Partitioned`: `days`, `hours` and `minutes` as `int32`, `seconds` as a `single` | 8 minutes |
| What it takes | `tiers[0].recipe.costs.mandatoryCost`, a tree of costs | three slots, below |

- **The tree of costs**: a `CraftingCost_Select` has a `nameInfo` (the slot's `debugName`, `SHELL`, and its display name's key, `@crafting_ui_slotname_shell`), a `count` and its `options`. An option is another select, or a material:
  - **`CraftingCost_Resource`**: `resource`, a `ResourceType` record; `quantity`, an `SStandardCargoUnit` in SCU; and `minQuality`, an `int32`. The Jennet takes 0.1 SCU of Torite, 0.04 of Silicon and 0.07 of Laranite.
  - **`CraftingCost_Item`**: `entityClass`, `quantity` and `minQuality`: an item, such as a creature's part, on 259 blueprints.
- **What a slot's quality does**: each slot's `context` names the stat its material's quality changes (`CraftingGameplayPropertyDef`, such as `GPP_ItemResource_PowerGeneration`) and how, over quality from 0 to 1,000. The Jennet's stator cores give a segment of power less below 400 and one more from 900. So the stats in "A Component's Stats" are an item's at the default quality (`CraftingGlobalParams.defaultCompositionQuality`, 500).
- **Counts**: 1,634 of the 1,635 have a recipe, each with one tier, every amount in SCU. Three let the player choose: any two of three slots, each with its own material. 937, the armour's, also point to an empty `CraftingResearch`. The least quality is 0 or 1 on all but 23 costs, which ask 500 to 900. A recipe takes from no time to 9,060 s (2.5 hours), 200 s at the median.
- **The materials** are 26 refined resources, Aslarite the most used and Quantanium the least. All 26 come from mining, once refined ("Mining").

### Who Gives a Blueprint

- **A pool**: a `BlueprintPoolRecord` holds `blueprintRewards`, each a `BlueprintReward` with a `weight` and a `blueprintRecord`. The 176 pools hold 840 entries and 754 blueprints; 2 entries name a record the database lacks. 84 pools hold one blueprint, the largest 18.
- **A contract gives a pool**: a `BlueprintRewards` among its results ("A Contract") names the pool, a `chance` (1 on all but 6 of 996, which have 0.25) and `missionResults`, the outcomes it is given on. Most likely one blueprint is drawn from the pool by weight. The archive doesn't say.
- **Others give pools too**: `ScenarioProgress.RoX_ScenarioProgress` (an event's reward tiers, 25 pools) and `MissionModifier_TemporaryBlueprint` (2).
- **The default blueprints**: `CraftingGlobalParams.defaultBlueprintSelection` names 9 every player has: a pistol and a rifle with their magazines, a set of light armour, and dismantling.
- **So who offers a blueprint is given for 694 of the 1,635**, through 126 pools that released contracts give: of the ship components 33 of 47 at size 0, 59 of 120 at size 1, 55 of 116 at size 2, 39 of 80 at size 3 and 1 of 18 at size 4; 87 of the 99 ship weapons; 302 of 937 pieces of armour and 115 of 213 personal weapons. 40 power plants are among them, 9 of them grade A. Besides the 9 default blueprints, the other 932 are in a pool no released contract gives (60) or in no pool at all (872). How those are got is not in the database.
- **An example**: the IonWave power plant's blueprint is in a pool of 14 that Foxwell Enforcement's escort contracts in Pyro give, from Contractor (2,200) for the easiest and from Sr. Contractor (5,800) for the harder ones.

## Contracts, Factions and Reputation

### A Contract

Contracts are generated from 113 `ContractGenerator` records, such as `InterSec_KillShip`. Each holds `generators`, handlers of several kinds: `ContractGeneratorHandler_Career` (221, with 2,168 `CareerContract` and 19 introductory contracts), `_List` (57, with 370 `Contract`), and a few series (21 contracts), service beacons (5) and PVP bounties (4). Counted on LIVE 4.10 over the fields that hold them (`contracts`, `introContracts`, `serviceBeaconContracts` and `PVPBountyContract`), 352 of the 2,587 contracts are `notForRelease`, which leaves 2,235. A handler has a `notForRelease` of its own, which holds back 361 more, so the contracts' extraction keeps 1,874 ("Contracts, Factions and Standings" in `docs/universe-store.md`). A released contract, in this document's counts, is one of the 2,235: its handler's flag is not counted. One generator's `ContractGeneratorHandler_Legacy` holds 419 `ContractLegacy` records besides, in `legacyContracts`, whose faction and the rest are in another record ("A Legacy Contract"), and the extraction keeps 386 of them.

| What | Where | Example (`InterSec_Bounty_Nyx_Hard`) |
|---|---|---|
| Its name | the contract's `debugName`, the ledger's `definition` (`docs/ledger-runs.md` "A Contract") | `InterSec_Bounty_Nyx_Hard` |
| Its ID | `id`, a GUID | |
| Its faction | the handler's `factionReputation`, a `FactionReputation` record | InterSec Defense Solutions |
| Its standing scope | the handler's `reputationScope`, an `SReputationScopeParams` | `FactionReputationScope` |
| The standings it is offered at | `minStanding` and `maxStanding` on a `CareerContract`, `SReputationStandingParams` records | Contractor to Elite Contractor |
| Where it is offered | the handler's `defaultAvailability.prerequisites` and the contract's `additionalPrerequisites` ("Where a Contract Is Offered") | Nyx, at a crime stat of 0 to 2 |
| Its title | `paramOverrides`' `Title`, a key | `@Intersec_KillShip_Title_Hard_001` |
| Its kind | `template`, a `ContractTemplate` | `Bounty` |
| What it gives | `contractResults.contractResults` | a calculated reward, 200 reputation, a blueprint pool |
| Its difficulty and time | `contractResults.difficulty` (four ratings, such as `Hard_PvE_or_Easy_PvP_action_5`) and `timeToComplete`, a `single` whose unit is not stated | 30 |

Of the 2,235 released contracts, 1,867 have a range of standings, 1,940 give a fixed amount of reputation, 737 give a blueprint pool, and 2,083 give a calculated reward. A calculated reward's aUEC is the game's servers' to work out: the archive holds no amount.

### A Legacy Contract

#534's probe read the 419 `ContractLegacy` records of LIVE 4.10 on the PC, as the earlier probes did, and counted them, listing none by name.

- **The record holds little of its own**: `id` (a GUID), `debugName`, `notForRelease` (17 are set), a `generationParams` of how many may be offered at once, and `missionBrokerEntry`, a reference to a `MissionBrokerEntry` record. Its `template`, `contractResults`, `additionalPrerequisites` and `paramOverrides` are empty on all 419, and its handler names no `factionReputation` and holds no prerequisites. So it names no faction, standing or area itself.
- **Its ID and name are the exact key, as a contract's are**: the 419 IDs and the 419 names are all different, none of them a `Contract`'s or a `CareerContract`'s, and no record has the ID. The developer's logs named 54 of them, each by its `debugName` and its `id` as the marker's `contractDefinitionId` ("How the Game's Names Join").
- **Its broker entry holds the rest**: each of the 402 whose own flag is not set names a different `MissionBrokerEntry`, whose record name is the contract's `debugName` after the struct (`MissionBrokerEntry.<debugName>`), though its record's GUID is not the contract's `id`. The entry has a `notForRelease` of its own, set on 16 of the 402, so that 386 are released by both.

What the broker entry holds, against what `contracts` keeps (`docs/universe-store.md` "Contracts, Factions and Standings"):

| What | Where in the `MissionBrokerEntry` | On LIVE 4.10 |
|---|---|---|
| Its faction and ladder | `reputationRequirements`, an `SReputationMissionRequirementsParams` whose `expression` holds one `SReputationMissionGiverRequirementParams`: `factionReputation` and `reputationScope` | Covalex Shipping on the Hauling ladder, all 402 |
| The standing it is offered at | the same requirement's `standing` and `comparison` | `GreaterThanOrEqualTo` a standing on 394, from `ReputationStanding_Hauling_Rank1` to `_Rank6`; `EqualTo` `_Rank0` on 8. No upper standing is named |
| The reputation it gives | `missionResultReputationRewards`, five `SReputationAmountListParams`, of which only the first holds an amount: an `SReputationAmountParams` with `factionReputation`, `reputationScope` and `reward`, an `SReputationRewardAmount` | the requirement's faction and ladder on all 402; 50 to 8,000, rising with the standing |
| Where it is offered | `locationMissionAvailable`, one `StarMapObject`, or `localityAvailable`, a `MissionLocality`: the same records a contract's prerequisites name | a place on 319, a locality on 83 |
| Its title | `title`, a key whose text holds `~mission(…)` tokens, as a contract's `Title` does | all 402 have text; 394 hold a token |
| Its kind | `type`, a `MissionType` record | five hauling types: `Hauling_Planetary`, `Hauling_Solar`, `Hauling_Local`, `Hauling_Interstellar` and `Hauling` |
| Its reward | `missionReward.reward`, an `int32` in `currencyType` `UEC` | a fixed amount on all 402, 172 different amounts |
| Its difficulty | `missionDifficulty`, an `int32` | 2 or 3, not the four ratings a contract has |
| Its giver | `missionGiverRecord`, a `MissionGiver`, and an organisation property naming a `MissionOrganization` | the giver's record has no faction field; the organisation is Covalex's, and was not read further |

- **The faction and ladder agree**: the requirement's and the reward's are the same on all 402. Which of the five reward lists is which outcome is not stated; the first is most likely success, since the others are empty.
- **Its aUEC is in the archive**, unlike a contract's calculated reward, which the game's servers work out.

The rest of the 2,584 `MissionBrokerEntry` records, those no released `ContractLegacy` names, are an older form of mission, with their own givers, rewards and localities. They were not traced further.

### Factions and Their Standings

- **A faction** is a `FactionReputation` record: 39 of them, 26 of which a contract's handler names. Its `displayName` is a key, `@InterSecDefenseSolutions_RepUI_Name`: "InterSec Defense Solutions". `global.ini` holds more under the same prefix: `_RepUI_Headquarters` ("Mars, Sol System"), `_Focus`, `_Founded`, `_Leadership` and `_Description`, lore rather than where the faction offers work.
- **A standing scope** is an `SReputationScopeParams`: 46 of them, each with a `displayName` and a `standingMap`: the most reputation it holds (`reputationCeiling`, an `int64`), where it starts (`initialReputation`) and its `standings`.
- **A standing** is an `SReputationStandingParams`: its `displayName`, the reputation it needs (`minReputation`, an `int64`), its drift (`driftReputation` over `driftTimeHours`) and `gated`, whose meaning is not stated. Ordered by `minReputation`, they are the standings in order.
- **Most contracts use one scope**: 1,471 of the released career contracts use `FactionReputationScope`, whose standings are Neutral (0), Jr. Contractor (800), Contractor (2,200), Sr. Contractor (5,800), Veteran Contractor (15,000), Head Contractor (38,000) and Elite Contractor (95,250). So each faction has its own reputation on a shared ladder. Hauling (293), Bounty Hunters Guild (39), Recco Battaglia's (32), Security (26), Affinity (14) and racing (7) have ladders of their own, Hauling's from Trainee to Master.
- **Some scopes are placeholders**: the `Faction_Band_` and `Guild` scopes' standings are named `<= PLACEHOLDER =>`, and no released contract was seen to use them.

### The Reputation a Contract Gives

- **A fixed amount**: a `ContractResult_LegacyReputation` among the results names a faction, a scope and a `reward`, an `SReputationRewardAmount` record with its `reputationAmount` (`int32`). InterSec's hard bounty gives 200. The amounts run from 10 to 16,000, most often 50, 100, 200 and 150. 48 contracts take 190,500 away, and 27 take 50 to 4,000.
- **None, or not stated**: 292 released contracts give none, and 3 others give a `ContractResult_CalculatedReputation`, with no amount.
- **When a contract is shared**, nothing found says whether the others gain it. Only a reputation prerequisite has `includePrerequisiteWhenSharing`.
- **So the contracts a standing opens** are the career contracts whose `minStanding` to `maxStanding` holds it, for the faction and scope of their handler. Which of them the board offers at a moment is the game's servers'.

### Where a Contract Is Offered

- **By area, not by a person**: a contract's prerequisites name where it is offered, through the player's mobiGlas:
  - `ContractPrerequisite_Locality`: a `MissionLocality` (20), each a list of `StarMapObject` records. `Stanton1` is Hurston with its moons and Lagrange stations; `RegionA` is part of Pyro.
  - `ContractPrerequisite_Location`: one `StarMapObject`, a system, a star or an outpost.
  - These are the store of places' own records, its keys ("What Is Kept" in `docs/locations.md`), so "available around Nyx" joins to the places.
- **Other prerequisites**: a crime stat's range, a reputation range or its exclusion, contracts completed before (by tag), and a location's property.
- **A person who gives contracts**: 23 `MissionGiver` records name a giver's entity, its faction and a `headquarters`. The in-person givers' places are text only: `@ReccoBattaglia_RepUI_Location` is "Levski, Delamar, Nyx". The organisations' are lore or a placeholder.

## Mining

### Where a Resource Is Found

The chain runs from a place to a resource:

1. **A provider**: a `HarvestableProviderPreset` (49) holds `harvestableGroups`, each with a `groupName` (`SpaceShip_Mineables`, `GroundVehicle_Mineables`, `FPS_Mineables`, salvage or plants), a `groupProbability`, and `harvestables`, each a `HarvestableElement` with a `relativeProbability`.
2. **A harvestable**: a `HarvestablePreset` (572) names the rock's `entityClass`.
3. **The rock's composition**: the rock's `MineableParams.composition`, a `MineableComposition` (249), holds its `depositName` (a key, "Quantainium (Raw)") and its parts, each a `MineableElement` with a least and a greatest percentage, a probability and a quality scale.
4. **The element**: a `MineableElement` (46) names its ore, a `ResourceType` (`Raw_Quantainium`), and its mining figures: instability, resistance and its optimal window.
5. **The refined resource**: the ore's `refinedVersion` (`Quantanium`), which recipes name. 30 ores have one; 7 gems, mined on foot or from a vehicle, have none.

- **A provider's place** is in the systems' object containers, which name it by GUID: a planet's or moon's in its `<body>/pivot.entxml`, and a belt's or a Lagrange field's in its own container (`aaronhalo.socpak`, `childcloud_s1_l1_01.socpak`). A scan of the 575 containers under `Data\ObjectContainers\PU\system\` found 41 of the 49. The other 8 are events, derelicts and generic clusters. 26 are also named after the place's own record (`HPP_Stanton1a`, `StarMapObject.Stanton1a`), but the belts and fields are not. The places' walk ties a planet's or moon's provider to its place, since the `Child` that names the body's container carries the body's `starMapRecord` ("What Is Read" in `docs/locations.md`): 25 on LIVE 4.10. A belt's or a field's is named only inside binary `.soc` entries, and the `Child` that names `aaronhalo.socpak` carries no `starMapRecord`, so those are tied to no place (#489).
- **Counts**: the providers hold 1,014 elements, 351 of them rocks with a composition (222 for ships, 54 for vehicles, 75 on foot). Salvage and plants have none. The rocks hold 33 resources: 26 ores, which refine into exactly the recipes' 26 materials, and the 7 gems. (4 more resources name a refined version, but no rock holds them.)
- **An example**: Quantanium's rock is in the ship group of every Stanton planet and moon, with a relative probability of 2 against 10 to 18 for the others, and in the Aaron Halo. No provider in Pyro or Nyx holds it. The rock is two parts Quantanium, 5.7 to 11.7 % and 28.3 to 78.3 %, and one of Beryl, 5 to 10 %.
- **What is partial**: a rock's chance can be compared within a provider, but the groups' probabilities are on different scales (6 on the planets, 0.3 in the Aaron Halo), so "the best spots" across places is not given, and what spawns is the game's servers' (#378).

### Decay in the Hold

Only raw Quantanium decays: its `ResourceType` has a `ResourceTypeVolatility` with `healthDecayPerSecond` 0.0675, and its cargo boxes an `SHealthComponentParams.Health` of 1,000. No unit says how these make a time (#378).

## Refining

- **The methods**: 9 `RefiningProcess` records, each a `refiningSpeed` and a `refiningQuality` (enums, such as `Slow` and `Careful`) and a `processName` key: "Dinyx Solventation", "Ferron Exchange", "Cormack Method" and the rest. The details key gives the game's own words, such as "High Yield // Low Cost // Slowest".
- **No figures**: no yield, time or cost for a method, an ore or a refinery is in the database. `CraftingProcess_Refining` and its `refinedOutput` are defined but have no instance. No other source is taken for them, so the crew member says it doesn't know (`docs/security/cloud-services.md` "The Price Download").

## How the Game's Names Join

- **`Game.log`'s purchase line** (`docs/game-log.md` "The Crew Member's Lines") names `itemClassGUID[…]`, which is the record's GUID, and `itemName[…]`, which is the record's name without `EntityClassDefinition.`, compared without case. In the developer's logs, every purchase line but one named a record both ways, the same record each time, ships among them. The probe only counted them, and read out no line.
- **`vehicle.state.class_name`** (`docs/telemetry-stream.md`) is the ship's class, the same form of name as the purchase line's ships. It was not checked against the stream, which only the ledger holds.
- **`Game.log`'s blueprint line** (`Received Blueprint: <item>`, `docs/game-log.md` "The Crew Member's Lines") names the item's display name. Matched to the items blueprints make, by the `global.ini` text of their name keys, 1,609 of the 1,620 names name one item; 11 name variants of one. In the 29 logs of this build on the PC at the probe, each of the 34 lines named one item, and so one blueprint. (The survey in `docs/game-log.md` counted fewer logs.)
- **`Game.log`'s contract marker** (`docs/game-log-travel.md` "Contracts") names `contract [<definition>]`, a contract's `debugName`; `contractDefinitionId[…]`, its `id`; and `generator name […]`, its `ContractGenerator` record's name. In the logs of this build, 13 of the 14 definitions seen named exactly one contract, its ID matched each time, and every generator name was a record's. The 2,587 contracts hold 2,565 names: 15 names stand for two contracts each, such as `Refueling_Decoy_Nyx`, and 7 contracts have none, so the ID is the exact key. A legacy contract is named the same way: in all the developer's logs, 54 IDs were a `ContractLegacy`'s `id`, each with its `debugName` as the definition ("A Legacy Contract"). Some definitions keep their name and change their ID between builds, so an ID from an older build's log may find nothing (#545).
- **A contract to its faction**: through its handler's `factionReputation` ("A Contract"), not the definition's first part. The ledger takes it from there, by the definition's ID, with the first part as a fallback (`docs/ledger-runs.md` "A Contract's Faction").
- **A blueprint to a contract**: blueprint → the pools that hold it → the contracts whose results give those pools → each one's faction, standings and area.
- **A recipe to where its materials are mined**: a recipe names refined resources; an ore's `refinedVersion` names its refined resource; a `MineableElement` names its ore; and so on up to the provider and its place ("Where a Resource Is Found").
- **A contract's area to the places**: `MissionLocality` and `StarMapObject` records, the store of places' keys ("Where a Contract Is Offered").
- **A ship to its components**: the stock loadout's entries, by port ("The Stock Loadout").
- **A component to its stats**: its own record's `Components` ("A Component's Stats").
- **A name to its text**: `global.ini`, as for the places.

## What Is Not There

The app reads only the archive's open entries, never decrypting one or holding a key to one (GAME-18): CIG chose to encrypt them, which says "not this", the open entries give every fact the scenarios need but a port's largest size, and the shop inventories would give no live prices. With no key in the code, neither the secret scan nor a reader of the repo has one to weigh. A patch that moves a needed fact into an encrypted entry takes it away; the probes of a new build find that. So a fact found only in an encrypted entry is among these.

Each stays "not given" or "partial" in `docs/crew-member-facts.md` "The Facts and Their Sources", or goes to another source:

- **Prices, and which shop sells an item**: set by the game's servers. `Data\Scripts\ShopInventories\` holds 120 files named for shops, Port Olisar's among them, which left the game years ago, and they are encrypted. They come from UEX (`docs/security/cloud-services.md` "The Price Download").
- **The claim's price**: only the multiplier is there. The ledger may give it, as the debit after a claim, once `Game.log`'s claim line is read (#370).
- **A port's largest size**, and so what else fits: in each ship's `Data\Scripts\Entities\Vehicles\Implementations\Xml\<ship>.xml`, which is encrypted. The app reads no encrypted entry (GAME-18), so it stays not given.
- **The quantum fuel a jump takes**: the drive's fields are there, but their units and how they turn into fuel over a distance are not stated. The fuel a leg takes stays the ledger's (`docs/ledger-measures.md` "The Fuel a Leg Usually Takes"), which has quantum fuel only from 5.0's stream (#376).
- **Heat as one figure**: the archive gives the temperatures and the rate of change per state, not a single "runs hotter" number. Which of them a comparison uses is #376.
- **Which record is the player's version of a ship**, when asked by name ("Which Record Is the Player's Ship").
- **How 932 blueprints are got**: they are in no pool a released contract gives ("Who Gives a Blueprint"). Whether one drops as loot, comes from an event, or can't be got yet is not in the database.
- **A contract's aUEC reward**, when it is calculated, as on 2,083 of the released contracts: the game's servers work it out.
- **What the contract board offers now**: the archive says what may be offered, at which standings and where, not what is offered at a moment.
- **Where an in-person giver stands**: only as text ("Where a Contract Is Offered").
- **How long a resource lasts in the hold, and where it is most likely found across places** (#378).
- **A refining method's yield, time and cost**: only its name and a line of text ("Refining"). No source is taken for them (`docs/security/cloud-services.md` "The Price Download").

## A Measure of the Whole

- **Counts**: 1,111 vehicles (about 250 names a player may own), 26,901 items, of which 754 are the core components (power plants, shields, coolers, quantum and jump drives, radars and fuel tanks), 696 of them named.
- **Time**, from a Release build on LIVE, each from opening the archive: every item with its stats 1.8 s, and every vehicle with its loadout flattened 2.4 s. The archive's directory and the database took 0.9 to 1.1 s of each, which the places' extraction spends already (about 1.2 s in `docs/locations.md` "What the Probe Showed"); the items took 0.7 s more and the vehicles 1.5 s. Read once for both, that is about 3.2 s. The probe peaked at 0.85 GB, since it kept the archive's 1,399,137 directory entries as objects, which the places command does not.
- **The rest's counts**: 1,635 blueprints with their recipes, 176 pools of 840 entries, 2,587 contracts in 113 generators (2,235 released, 1,874 of them in a released handler) besides 419 legacy contracts, 39 factions, 46 standing scopes, 23 givers, 20 localities, 49 providers of 1,014 elements, 572 harvestables, 249 compositions, 46 elements and 9 refining methods.
- **The rest's time**: each of blueprints, pools, contracts, standings and mining took under 0.1 s once the database was read; the probe ran each from opening the archive in 0.9 to 1.0 s. Finding the providers in the containers took 6.3 s, since the probe read every file of 575 containers whole and peaked at 2.4 GB. The places' walk, which opens only the containers it needs, would likely find them for little more, but that was not tried.
- **Size**, as tab-separated text: all 26,901 items with their stats 5.6 MB; the 1,111 vehicles' summaries 0.5 MB, and their flattened loadouts 14.8 MB. Kept to the 297 ships without a variant's suffix and the 754 core components, the loadouts are 37,347 rows, 3.1 MB, of which 2,879 rows are core components. The contracts, with every prerequisite and result as text, 1.4 MB; the recipes 0.5 MB; the pools, standings and mining 0.3 MB together.
