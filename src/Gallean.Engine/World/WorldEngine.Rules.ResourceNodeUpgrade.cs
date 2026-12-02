namespace Gallean.Engine;

internal partial class WorldEngine
{
    /// <summary>
    /// Gallean Upgrade, mine upgrades on large maps (docs/large-map-economy.md). At every turn start:
    /// an upgrade whose land now belongs to someone else than the player who runs it is paused (captured; turns done
    /// are kept). Checking at every player's turn start (not only the payer's) means a capture is noticed before the
    /// payer can retake the land, so the original owner too pays the remaining share to resume (user decision 2B).
    /// Then the starting player's running upgrades advance one turn and complete into the new level when done.
    /// Income for this turn start is computed on the state before these events, so a mine produces nothing on the
    /// turn its upgrade completes: an N-turn upgrade costs N turns of income.
    /// </summary>
    private sealed class TurnStartedResourceNodeUpgradeRule(IEngineContext context) : WorldEventRule(context)
    {
        public override EventRuleResult<WorldEvent> Visit(WorldTurnStartedEvent ev, WorldState state)
        {
            if (!MineUpgradeCalculator.AppliesTo(state) || !state.ResourceNodes.Values.Any(node => node.Upgrade is { Paused: false }))
            {
                return EventRuleResult<WorldEvent>.Empty;
            }

            WorldPlan plan = WorldPlan.For(state);
            List<WorldEvent> events = [];

            foreach (WorldResourceNode node in state.ResourceNodes.Values)
            {
                if (node.Upgrade is not { Paused: false } upgrade)
                {
                    continue;
                }

                if (plan.GetLandOwner(node.Position) != upgrade.PlayerId)
                {
                    events.Add(new WorldResourceNodeUpgradePausedEvent(node.Id));
                }
                else if (upgrade.PlayerId == ev.PlayerId)
                {
                    int turnsDone = upgrade.TurnsDone + 1;

                    events.Add(turnsDone >= upgrade.TotalTurns
                        ? new WorldResourceNodeUpgradeCompletedEvent(upgrade.PlayerId, node.Id, upgrade.TargetLevel)
                        : new WorldResourceNodeUpgradeProgressedEvent(node.Id, turnsDone));
                }
            }

            return EventRuleResult<WorldEvent>.Append([.. events]);
        }
    }
}
