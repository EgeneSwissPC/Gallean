using CommandResult = Gallean.Engine.ICommandResult<Gallean.Engine.WorldCommandError, Gallean.Engine.WorldEvent, Gallean.Engine.WorldGetResourceNodeInfoCommand.Result>;

namespace Gallean.Engine;

public sealed record WorldGetResourceNodeInfoCommand(WorldPlayerId PlayerId, WorldPosition Position) : IWorldCommand<WorldGetResourceNodeInfoCommand.Result>
{
    public sealed record Result(WorldResourceSet Income)
    {
        // Gallean Upgrade, mine upgrades (docs/large-map-economy.md). The fields below are filled on large maps only.
        public int Level { get; init; } = 1;

        // Mines can be upgraded on this map.
        public bool CanBeUpgraded { get; init; }

        public int MaxLevel { get; init; } = 1;

        // The upgrade in progress or paused (target level, turns done/total, payer, paused flag); null = none.
        public WorldResourceNodeUpgrade? Upgrade { get; init; }

        // Income at the next level (or the upgrade's target level) for the asking player; null at the top level.
        public WorldResourceSet? NextLevelIncome { get; init; }

        // Gold and turns of the upgrade to the next level; null when there is none or one is already under way.
        public int? NextUpgradeCost { get; init; }

        public int? NextUpgradeTurns { get; init; }

        // Gold to resume the paused upgrade (remaining share); null when no upgrade is paused.
        public int? ResumeCost { get; init; }

        // Why the asking player can't start/resume an upgrade now (null = they can).
        public WorldCommandError? UpgradeError { get; init; }
    }

    public CommandResult Execute(WorldState state, IEngineContext context)
    {
        WorldPlan plan = WorldPlan.For(state);
        WorldResourceNode? node = plan.GetResourceNodeAt(Position);

        if (node is null)
        {
            return CommandResult.Fail(WorldCommandError.ResourceNodeNotFound);
        }

        WorldPlayer player = state.Players[PlayerId];
        WorldResourceSet income = PlayerIncomeCalculator.GetResourceNodeIncome(player, node, state, context);

        if (!MineUpgradeCalculator.AppliesTo(state))
        {
            return CommandResult.Success(new Result(income), []);
        }

        ScenarioDefinition scenario = context.Scenario.Definition;
        WorldPlayerId? landOwner = plan.GetLandOwner(node.Position);
        WorldResourceNodeUpgrade? upgrade = node.Upgrade;
        int? nextLevel = upgrade?.TargetLevel ?? (node.Level < MineUpgradeCalculator.MaxLevel ? node.Level + 1 : null);
        bool paused = upgrade is not null && !MineUpgradeCalculator.IsActive(upgrade, landOwner);

        Result result = new(income)
        {
            Level = node.Level,
            CanBeUpgraded = true,
            MaxLevel = MineUpgradeCalculator.MaxLevel,
            Upgrade = upgrade is null ? null : upgrade with { Paused = paused },
            NextLevelIncome = nextLevel is { } level ? PlayerIncomeCalculator.GetResourceNodeLevelIncome(player, node, level, state, context) : null,
            NextUpgradeCost = upgrade is null && nextLevel is { } costLevel ? MineUpgradeCalculator.GetUpgradeCost(costLevel, scenario) : null,
            NextUpgradeTurns = upgrade is null && nextLevel is { } turnsLevel ? MineUpgradeCalculator.GetUpgradeTurns(turnsLevel, scenario) : null,
            ResumeCost = paused ? MineUpgradeCalculator.GetResumeCost(upgrade!, scenario) : null,
            UpgradeError = WorldUpgradeResourceNodeCommand.GetError(state, context, PlayerId, node, out _)
        };

        return CommandResult.Success(result, []);
    }
}
