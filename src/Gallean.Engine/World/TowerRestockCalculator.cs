using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade (docs/large-map-tower-restock.md): on large maps every mage tower gains one spell per restock round.
/// Candidates are the spells of the tower's type (its races; none set = all five playable races) that it doesn't sell
/// yet. A spell level is drawn by the map's level weights (SRules TOWER_RESTOCK_WEIGHTS, levels 1-5) among levels that
/// still have candidates, then a spell of that level uniformly; both draws use the engine's random provider.
/// </summary>
internal static class TowerRestockCalculator
{
    public const int LevelCount = 5;
    public const int DefaultInterval = 1;
    public const int MaxInterval = 50;
    public const int MaxWeight = 100;

    public static ImmutableArray<int> DefaultWeights { get; } = [35, 25, 20, 12, 8];

    // The five races a tower type can hold, in the order the editor shows them.
    public static ImmutableArray<WorldRace> PlayableRaces { get; } = [WorldRace.Human, WorldRace.Dwarf, WorldRace.Heretic, WorldRace.Undead, WorldRace.Elf];

    private static readonly ConditionalWeakTable<IGameDefinitionProvider, Pool> Pools = [];

    public static ImmutableArray<int> GetWeights(ScenarioDefinition scenario)
    {
        return scenario.TowerRestockWeights.IsDefaultOrEmpty ? DefaultWeights : scenario.TowerRestockWeights;
    }

    // True when the round that just started (state.TurnInfo.TurnNumber is already the new turn) restocks the towers.
    public static bool IsRestockRound(WorldState state, ScenarioDefinition scenario)
    {
        int interval = scenario.TowerRestockInterval;

        return LargeMapRules.AppliesTo(state.Map) && interval > 0 && state.TurnInfo.TurnNumber % interval == 0;
    }

    // The races a tower may gain spells from: its type, or all five when it has none.
    public static ImmutableArray<WorldRace> GetRaces(WorldMageSite site)
    {
        return site.TowerRaces.IsDefaultOrEmpty ? PlayableRaces : site.TowerRaces;
    }

    // Spells of the five playable races with levels 1-5, in spell ID order; cached per definition provider.
    public static ImmutableArray<WorldSpellDefinition> GetPool(IGameDefinitionProvider definitions)
    {
        return Pools.GetValue(definitions, provider => new Pool(
            [.. provider.GetSpells().Where(spell => PlayableRaces.Contains(spell.Race) && spell.Level is >= 1 and <= LevelCount).OrderBy(spell => spell.Id.Value, StringComparer.OrdinalIgnoreCase)])).Spells;
    }

    // One draw for a tower; null when nothing can be drawn (full tower, all weights 0 for the levels left).
    public static WorldSpellDefinitionId? Draw(WorldMageSite site, ImmutableArray<WorldSpellDefinition> pool, ImmutableArray<int> weights, IRandomProvider random)
    {
        ImmutableArray<WorldRace> races = GetRaces(site);
        HashSet<WorldSpellDefinitionId> sold = [.. site.Spells];
        List<WorldSpellDefinitionId>[] levels = [.. Enumerable.Range(0, LevelCount).Select(_ => new List<WorldSpellDefinitionId>())];

        foreach (WorldSpellDefinition spell in pool)
        {
            if (races.Contains(spell.Race) && !sold.Contains(spell.Id))
            {
                levels[spell.Level - 1].Add(spell.Id);
            }
        }

        int total = 0;

        for (int level = 0; level < LevelCount; level++)
        {
            total += GetUsableWeight(levels, weights, level);
        }

        if (total <= 0)
        {
            return null;
        }

        int roll = random.Next(total);

        for (int level = 0; level < LevelCount; level++)
        {
            int weight = GetUsableWeight(levels, weights, level);

            if (roll < weight)
            {
                return levels[level][random.Next(levels[level].Count)];
            }

            roll -= weight;
        }

        return null;
    }

    private static int GetUsableWeight(List<WorldSpellDefinitionId>[] levels, ImmutableArray<int> weights, int level)
    {
        return level < weights.Length && levels[level].Count > 0 ? Math.Max(0, weights[level]) : 0;
    }

    // Parses "35,25,20,12,8" (SRules TOWER_RESTOCK_WEIGHTS); null or empty = defaults (empty table).
    public static ImmutableArray<int> ParseWeights(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        ImmutableArray<int> values = [.. text.Split(',').Select(part => Math.Clamp(int.Parse(part.Trim(), CultureInfo.InvariantCulture), 0, MaxWeight))];

        if (values.Length != LevelCount)
        {
            throw new InvalidDataException($"Tower restock weights need {LevelCount} values, got '{text}'.");
        }

        return values;
    }

    public static string? FormatWeights(ImmutableArray<int> weights)
    {
        return weights.IsDefaultOrEmpty ? null : string.Join(",", weights.Select(value => value.ToString(CultureInfo.InvariantCulture)));
    }

    // Parses "Human,Elf" (SSite TOWER_RACES); null or empty = no type (all races). Unknown or non-playable names are
    // an error; duplicates are dropped and the result follows PlayableRaces order.
    public static ImmutableArray<WorldRace> ParseRaces(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        HashSet<WorldRace> races = [];

        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse(part, ignoreCase: true, out WorldRace race) || !PlayableRaces.Contains(race))
            {
                throw new InvalidDataException($"Unknown tower race '{part}' in '{text}'.");
            }

            races.Add(race);
        }

        return Normalize(races);
    }

    // The races in PlayableRaces order without duplicates or non-playable races; all five = empty (no type).
    public static ImmutableArray<WorldRace> Normalize(IEnumerable<WorldRace> races)
    {
        HashSet<WorldRace> set = [.. races];
        ImmutableArray<WorldRace> result = [.. PlayableRaces.Where(set.Contains)];

        return result.Length == PlayableRaces.Length ? [] : result;
    }

    public static string? FormatRaces(ImmutableArray<WorldRace> races)
    {
        return races.IsDefaultOrEmpty ? null : string.Join(",", races.Select(race => race.ToString()));
    }

    private sealed record Pool(ImmutableArray<WorldSpellDefinition> Spells);
}
