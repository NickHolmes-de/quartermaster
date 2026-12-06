using Quartermaster.GameData.Extraction;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the extraction's mining providers, rocks and refining methods to the <c>universe</c> tables
/// <c>provider_places</c>, <c>provider_rocks</c>, <c>rocks</c>, <c>rock_parts</c> and <c>refining_methods</c>
/// (docs/universe-store.md "Mining and Refining"), which the extraction's command writes into the universe's file
/// (<see cref="UniverseFile"/>). The app reads them only by copying the file's tables, so no mapping back is needed.
/// </summary>
internal static class MiningAdapter
{
    /// <summary>Adds the rows of <paramref name="mining"/> to <paramref name="rows"/>, the <c>universe</c> schema's.</summary>
    public static void Add(StoreRows rows, MiningResult mining)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(mining);
        foreach (var place in mining.ProviderPlaces)
        {
            rows.Add(StoreTables.ProviderPlaces, place.Provider, place.Place);
        }

        foreach (var rock in mining.ProviderRocks)
        {
            rows.Add(StoreTables.ProviderRocks, rock.Provider, rock.MinedBy, rock.Rock, rock.Share);
        }

        foreach (var rock in mining.Rocks)
        {
            rows.Add(StoreTables.Rocks, rock.Rock, rock.Name);
            foreach (var part in rock.Parts)
            {
                rows.Add(StoreTables.RockParts, rock.Rock, part.Ore, part.LeastShare, part.MostShare);
            }
        }

        foreach (var method in mining.RefiningMethods)
        {
            rows.Add(StoreTables.RefiningMethods, method.Method, method.Name, method.Speed, method.Yield);
        }
    }
}
