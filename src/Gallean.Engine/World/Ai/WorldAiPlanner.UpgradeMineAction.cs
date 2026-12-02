namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    // Gallean Upgrade, large-map economy phase 3 (docs/large-map-economy.md, decision 4): our AIs upgrade mines on their
    // own land when the extra income pays the cost back within the profile's payback turns (counting the turns the
    // mine produces nothing), cheapest payback first, and resume captured half-done upgrades under the same test.
    // At or above the gold spending line it upgrades whatever it can afford. Only on large maps; Classic never does.
    // Priority -1: it only plays when no other economy action (leaders, buildings, units, spells, city upgrades)
    // wants to act, so it never takes gold they would have used this step.
    private sealed record UpgradeMineAction(WorldAiContext Context, int Priority) : AbstractEconomyAction(Context, Priority)
    {
        public const int ActionPriority = -1;

        // Below the spending line an upgrade must leave this much gold (like site purchases).
        public const int GoldKept = 500;

        public override WorldAiActionPlan? Plan(WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
        {
            WorldPlayer player = state.Players[playerId];

            if (!Context.Profile.UpgradeMines || !MineUpgradeCalculator.AppliesTo(state) || !WorldHelpers.IsRacePlayable(player.Race))
            {
                return null;
            }

            WorldUpgradeResourceNodeCommand? best = FindBest(state, player, Context.Profile, Context.Engine);

            return best is null ? null : MakePlan(MaxScore / 2, best, memory);
        }

        // The mine to upgrade or resume now, or null.
        public static WorldUpgradeResourceNodeCommand? FindBest(WorldState state, WorldPlayer player, WorldAiProfile profile, IEngineContext context)
        {
            bool spending = WorldAiSpending.IsGoldSpending(profile, player, context.Globals);
            WorldPlan plan = WorldPlan.For(state);
            ScenarioDefinition scenario = context.Scenario.Definition;
            List<WorldStack>? threats = null;
            int paybackLimit = WorldAiSpending.GetMinePaybackTurns(profile, state.TurnInfo.TurnNumber);
            (WorldUpgradeResourceNodeCommand Command, double Payback, int Cost)? best = null;

            foreach (WorldResourceNode node in state.ResourceNodes.Values.OrderBy(node => node.Id.Value, StringComparer.Ordinal))
            {
                if (plan.GetLandOwner(node.Position) != player.Id ||
                    WorldUpgradeResourceNodeCommand.GetError(state, context, player.Id, node, out WorldResourceSet costSet) is not null)
                {
                    continue;
                }

                int cost = costSet.Gold;

                if (!spending && player.Resources.Gold - cost < GoldKept)
                {
                    continue;
                }

                (int targetLevel, int turns) = node.Upgrade is { } upgrade
                    ? (upgrade.TargetLevel, Math.Max(0, upgrade.TotalTurns - upgrade.TurnsDone))
                    : (node.Level + 1, MineUpgradeCalculator.GetUpgradeTurns(node.Level + 1, scenario));

                long current = Sum(PlayerIncomeCalculator.GetResourceNodeLevelIncome(player, node, node.Level, state, context));
                long gain = Sum(PlayerIncomeCalculator.GetResourceNodeLevelIncome(player, node, targetLevel, state, context)) - current;

                if (gain <= 0)
                {
                    continue;
                }

                // Payback = (cost + income lost while it upgrades) / extra income per turn.
                long total = cost + current * turns;
                double payback = (double)total / gain;

                if (!spending && total > gain * paybackLimit)
                {
                    continue;
                }

                threats ??= FindThreats(state, player, context);

                if (IsThreatened(node, threats, context))
                {
                    continue;
                }

                if (best is null || payback < best.Value.Payback || (payback == best.Value.Payback && cost < best.Value.Cost))
                {
                    best = (new WorldUpgradeResourceNodeCommand(node.Id), payback, cost);
                }
            }

            return best?.Command;
        }

        // Hostile armies the player sees that may move (neutrals count, like every "enemy" test of the AI). Armies told
        // to stand or guard stay where they are, so they can't step onto the land: on generated large maps every neutral
        // guard stands, often next to a mine, and counting them blocked almost every mine.
        private static List<WorldStack> FindThreats(WorldState state, WorldPlayer player, IEngineContext context)
        {
            return state.Stacks.Values
                .Where(stack => stack.OwnerId != player.Id &&
                                stack.Order is not (WorldStackOrder.Stand or WorldStackOrder.Guard) &&
                                DiplomacyCalculator.IsHostile(state, player.Id, stack.OwnerId) &&
                                player.FogOfWar.Get(stack.Position.X, stack.Position.Y))
                .ToList();
        }

        // An enemy army can reach the mine next turn: its full movement points at the cheapest step cost (roads, 1 per
        // tile) cover the straight-line distance. An upper bound, no path search.
        private static bool IsThreatened(WorldResourceNode node, List<WorldStack> threats, IEngineContext context)
        {
            foreach (WorldStack stack in threats)
            {
                int reach = context.UnitStats.GetWorldStackStats(stack).MaxMovementPoints;

                if (stack.Position.GetDistance(node.Position) <= reach)
                {
                    return true;
                }
            }

            return false;
        }

        private static long Sum(WorldResourceSet set)
        {
            return (long)set.Gold + set.DeathMana + set.RuneMana + set.LifeMana + set.InfernalMana + set.GroveMana;
        }
    }
}
