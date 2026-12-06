using System.Collections.Immutable;
using Gallean.Common;
using CommandResult = Gallean.Engine.ICommandResult<Gallean.Engine.WorldCommandError, Gallean.Engine.WorldEvent, Gallean.Engine.WorldGetFinancesOverviewCommand.Result>;

namespace Gallean.Engine;

// Gallean Upgrade (docs/finances-overview.md): one row per gold mine and mana source the current player owns (the
// owner of its land), with level, upgrade and income; with IncludeVisible also every other mine on a tile the player
// has explored. Read-only; reuses MineUpgradeCalculator and PlayerIncomeCalculator.
public sealed record WorldGetFinancesOverviewCommand : IWorldCommand<WorldGetFinancesOverviewCommand.Result>
{
    // Also return mines of other players and unowned mines on explored tiles.
    public bool IncludeVisible { get; init; }

    public sealed record Mine(
        WorldResourceNodeId NodeId,
        WorldPosition Position,
        WorldResourceType ResourceType,
        WorldPlayerId? OwnerId,
        int Level,
        int MaxLevel,
        int Income)
    {
        // The current player owns the mine's land.
        public bool IsOwn { get; init; }

        // Own mines only (other players' upgrades stay hidden): the upgrade in progress or paused, Paused resolved
        // like the mine popup (a captured upgrade counts as paused); null = none.
        public WorldResourceNodeUpgrade? Upgrade { get; init; }

        // Own mines only: gold to resume the paused upgrade.
        public int? ResumeCost { get; init; }

        // Own mines on large maps only (phase 2, the row's Upgrade button): gold and turns of the upgrade to the next
        // level (null when one is under way or paused, or at the top level), and why the player can't start/resume an
        // upgrade now (null = they can), like the mine popup's WorldGetResourceNodeInfoCommand.
        public int? NextUpgradeCost { get; init; }

        public int? NextUpgradeTurns { get; init; }

        public WorldCommandError? UpgradeError { get; init; }
    }

    public sealed record Result(ImmutableArray<Mine> Mines, WorldResourceSet Totals, bool HasLevels)
    {
        public bool Equals(Result? other)
        {
            return other is not null && Mines.SequenceEqual(other.Mines) && Totals == other.Totals && HasLevels == other.HasLevels;
        }

        public override int GetHashCode()
        {
            HashCode hash = new();

            foreach (Mine mine in Mines)
            {
                hash.Add(mine);
            }

            hash.Add(Totals);
            hash.Add(HasLevels);

            return hash.ToHashCode();
        }
    }

    public CommandResult Execute(WorldState state, IEngineContext context)
    {
        WorldPlayer player = state.CurrentPlayer;
        WorldPlan plan = WorldPlan.For(state);
        bool hasLevels = MineUpgradeCalculator.AppliesTo(state);
        ScenarioDefinition scenario = context.Scenario.Definition;
        ImmutableArray<Mine>.Builder mines = ImmutableArray.CreateBuilder<Mine>();

        foreach (WorldResourceNode node in state.ResourceNodes.Values)
        {
            WorldPlayerId? owner = plan.GetLandOwner(node.Position);
            bool isOwn = owner == player.Id;

            if (!isOwn && (!IncludeVisible || !IsExplored(player.FogOfWar, node.Position)))
            {
                continue;
            }

            WorldResourceSet income = PlayerIncomeCalculator.GetResourceNodeIncome(player, node, state, context);
            WorldResourceNodeUpgrade? upgrade = null;
            int? resumeCost = null;
            int? nextCost = null;
            int? nextTurns = null;
            WorldCommandError? upgradeError = null;

            if (isOwn && hasLevels && node.Upgrade is { } running)
            {
                bool paused = !MineUpgradeCalculator.IsActive(running, owner);

                upgrade = running with { Paused = paused };
                resumeCost = paused ? MineUpgradeCalculator.GetResumeCost(running, scenario) : null;
            }

            if (isOwn && hasLevels)
            {
                if (node.Upgrade is null && node.Level < MineUpgradeCalculator.MaxLevel)
                {
                    nextCost = MineUpgradeCalculator.GetUpgradeCost(node.Level + 1, scenario);
                    nextTurns = MineUpgradeCalculator.GetUpgradeTurns(node.Level + 1, scenario);
                }

                upgradeError = WorldUpgradeResourceNodeCommand.GetError(state, context, player.Id, node, out _);
            }

            mines.Add(new Mine(
                node.Id,
                node.Position,
                node.ResourceType,
                owner,
                hasLevels ? node.Level : 1,
                hasLevels ? MineUpgradeCalculator.MaxLevel : 1,
                GetAmount(income, node.ResourceType))
            {
                IsOwn = isOwn,
                Upgrade = upgrade,
                ResumeCost = resumeCost,
                NextUpgradeCost = nextCost,
                NextUpgradeTurns = nextTurns,
                UpgradeError = upgradeError
            });
        }

        // The income screen's mine column, so both screens always show the same totals.
        WorldResourceSet totals = PlayerIncomeCalculator.GetIncomeInfo(player, state, context).ResourceNodes;

        return CommandResult.Success(new Result(mines.ToImmutable(), totals, hasLevels), []);
    }

    private static bool IsExplored(ImmutableBitmap fog, WorldPosition position)
    {
        return position.X >= 0 && position.Y >= 0 && position.X < fog.Width && position.Y < fog.Height && fog.Get(position.X, position.Y);
    }

    private static int GetAmount(WorldResourceSet resources, WorldResourceType type)
    {
        return type switch
        {
            WorldResourceType.Gold => resources.Gold,
            WorldResourceType.DeathMana => resources.DeathMana,
            WorldResourceType.RuneMana => resources.RuneMana,
            WorldResourceType.LifeMana => resources.LifeMana,
            WorldResourceType.InfernalMana => resources.InfernalMana,
            WorldResourceType.GroveMana => resources.GroveMana
        };
    }
}
