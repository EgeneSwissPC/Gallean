using System.Collections.Immutable;
using System.Globalization;

namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade, mine upgrades on large maps (docs/large-map-economy.md): gold mines and mana sources have levels
/// 1-5. Income, upgrade costs and turns come from the map rules (SRules.json MINE_INCOME, MINE_UPGRADE_COST,
/// MINE_UPGRADE_TURNS) with the spec's defaults.
/// </summary>
internal static class MineUpgradeCalculator
{
    public const int MaxLevel = 5;
    public const int UpgradeCount = MaxLevel - 1;

    public static readonly ImmutableArray<int> DefaultUpgradeCost = [500, 1000, 2000, 4000];
    public static readonly ImmutableArray<int> DefaultUpgradeTurns = [2, 3, 4, 5];

    public static bool AppliesTo(WorldState state)
    {
        return LargeMapRules.AppliesTo(state.Map);
    }

    // Income of a mine of this level per turn (before difficulty/AI scaling). Empty table = level x ResourceNodeIncome
    // (50 / 100 / 150 / 200 / 250).
    public static int GetLevelIncome(int level, ScenarioDefinition scenario, GlobalVariables globals)
    {
        int clamped = Math.Clamp(level, 1, MaxLevel);

        return scenario.MineIncome.IsDefaultOrEmpty ? globals.ResourceNodeIncome * clamped : scenario.MineIncome[clamped - 1];
    }

    // Gold for the upgrade to targetLevel (2-5).
    public static int GetUpgradeCost(int targetLevel, ScenarioDefinition scenario)
    {
        return Lookup(scenario.MineUpgradeCost, DefaultUpgradeCost, targetLevel);
    }

    public static int GetUpgradeTurns(int targetLevel, ScenarioDefinition scenario)
    {
        return Math.Max(1, Lookup(scenario.MineUpgradeTurns, DefaultUpgradeTurns, targetLevel));
    }

    private static int Lookup(ImmutableArray<int> table, ImmutableArray<int> fallback, int targetLevel)
    {
        ImmutableArray<int> values = table.IsDefaultOrEmpty ? fallback : table;

        return values[Math.Clamp(targetLevel, 2, MaxLevel) - 2];
    }

    // The mine's base income amount for whoever owns its land (landOwner). An upgrade run by that owner and not paused
    // makes the mine produce nothing; a paused upgrade (or one whose land was just taken) leaves it working at its
    // current level. Small maps: always the game's ResourceNodeIncome.
    public static int GetIncomeAmount(WorldResourceNode node, WorldPlayerId? landOwner, WorldState state, IEngineContext context)
    {
        if (!AppliesTo(state))
        {
            return context.Globals.ResourceNodeIncome;
        }

        if (IsActive(node.Upgrade, landOwner))
        {
            return 0;
        }

        return GetLevelIncome(node.Level, context.Scenario.Definition, context.Globals);
    }

    // The upgrade is running: not paused and its payer still owns the land.
    public static bool IsActive(WorldResourceNodeUpgrade? upgrade, WorldPlayerId? landOwner)
    {
        return upgrade is not null && !upgrade.Paused && upgrade.PlayerId == landOwner;
    }

    // Gold to resume a paused upgrade: the remaining share of the full cost, as whole percent of the turns left,
    // rounded up to whole gold. 3-turn upgrade with 1 turn left: 33 % of 1000 = 330.
    public static int GetResumeCost(WorldResourceNodeUpgrade upgrade, ScenarioDefinition scenario)
    {
        int cost = GetUpgradeCost(upgrade.TargetLevel, scenario);
        int remaining = Math.Max(0, upgrade.TotalTurns - upgrade.TurnsDone);
        long percent = (long)remaining * 100 / Math.Max(1, upgrade.TotalTurns);

        return (int)(((long)cost * percent + 99) / 100);
    }

    public static ImmutableArray<int> Parse(string? text, int count, string name)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        string[] parts = text.Split(',', StringSplitOptions.TrimEntries);

        if (parts.Length != count)
        {
            throw new InvalidDataException($"{name} needs {count} values, got '{text}'.");
        }

        return [.. parts.Select(part => Math.Max(0, int.Parse(part, NumberStyles.Integer, CultureInfo.InvariantCulture)))];
    }

    public static string? Format(ImmutableArray<int> table)
    {
        return table.IsDefaultOrEmpty ? null : string.Join(",", table.Select(value => value.ToString(CultureInfo.InvariantCulture)));
    }
}
