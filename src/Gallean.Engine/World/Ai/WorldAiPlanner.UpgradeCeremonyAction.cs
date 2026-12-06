namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    // Gallean Upgrade, upgrade ceremony phase 2 (docs/upgrade-ceremony.md, "AI use"): when very rich, our AIs train an
    // idle army at home. The army must stand on the AI's own land with movement left and no enemy army or city within
    // its reach this turn. The AI then holds a ceremony on a tile next to it with the strongest summon (most experience
    // for the kill) that the battle estimator says the army beats without losing a unit; its usual attack logic then
    // fights the neutral. Very rich = after paying the 4x cost it still holds at least the classic cap (9999) of every
    // resource the ceremony costs. Only on large maps; Classic never does.
    // Priority -1 like mine upgrades: it only plays when no other economy action wants to act.
    private sealed record UpgradeCeremonyAction(WorldAiContext Context, int Priority) : AbstractEconomyAction(Context, Priority)
    {
        public const int ActionPriority = -1;

        public override WorldAiActionPlan? Plan(WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
        {
            WorldPlayer player = state.Players[playerId];

            if (!Context.Profile.HoldUpgradeCeremonies || !LargeMapRules.AppliesTo(state.Map) || !WorldHelpers.IsRacePlayable(player.Race))
            {
                return null;
            }

            WorldCastSpellCommand? best = FindBest(state, player, Context);

            return best is null ? null : MakePlan(MaxScore / 2, best, memory);
        }

        public static WorldCastSpellCommand? FindBest(WorldState state, WorldPlayer player, WorldAiContext context)
        {
            IEngineContext engine = context.Engine;
            List<(WorldSpellDefinitionId SpellId, int Experience)> spells = FindAffordableSpells(state, player, engine);

            if (spells.Count == 0)
            {
                return null;
            }

            WorldPlan plan = WorldPlan.For(state);

            foreach (WorldStack army in state.Stacks.Values
                         .Where(stack => stack.OwnerId == player.Id)
                         .OrderBy(stack => stack.Id.Value, StringComparer.Ordinal))
            {
                if (!IsIdleArmyAtHome(state, player, army, plan, engine))
                {
                    continue;
                }

                foreach ((WorldSpellDefinitionId spellId, _) in spells)
                {
                    WorldCastSpellCommand? command = FindCeremonyNextTo(state, player, army, spellId, plan, context);

                    if (command is not null)
                    {
                        return command;
                    }
                }
            }

            return null;
        }

        // Summon spells whose ceremony is allowed now and leaves the AI very rich, strongest (most experience) first.
        private static List<(WorldSpellDefinitionId SpellId, int Experience)> FindAffordableSpells(WorldState state, WorldPlayer player, IEngineContext engine)
        {
            int keep = engine.Globals.MaxResourceAmount;
            List<(WorldSpellDefinitionId SpellId, int Experience)> spells = [];

            foreach (WorldSpellDefinitionId spellId in player.Spellbook.Acquired)
            {
                SpellCalculator.CastInfo? info = SpellCalculator.GetCeremonyCastInfo(spellId, state, player, engine);

                if (info is not { Error: null } || !LeavesVeryRich(player.Resources, info.Cost, keep))
                {
                    continue;
                }

                WorldSummonStackSpellEffect effect = (WorldSummonStackSpellEffect)engine.Definitions.GetSpell(spellId).Effect;
                spells.Add((spellId, engine.Definitions.GetUnit(effect.Unit).ExperienceKilled));
            }

            return [.. spells.OrderByDescending(spell => spell.Experience).ThenBy(spell => spell.SpellId.Value, StringComparer.Ordinal)];
        }

        internal static bool LeavesVeryRich(WorldResourceSet resources, WorldResourceSet cost, int keep)
        {
            return Leaves(resources.Gold, cost.Gold) &&
                   Leaves(resources.DeathMana, cost.DeathMana) &&
                   Leaves(resources.RuneMana, cost.RuneMana) &&
                   Leaves(resources.LifeMana, cost.LifeMana) &&
                   Leaves(resources.InfernalMana, cost.InfernalMana) &&
                   Leaves(resources.GroveMana, cost.GroveMana);

            bool Leaves(int have, int pay) => pay <= 0 || (long)have - pay >= keep;
        }

        private static bool IsIdleArmyAtHome(WorldState state, WorldPlayer player, WorldStack army, WorldPlan plan, IEngineContext engine)
        {
            (_, _, UnitDefinition leader) = army.GetLeader(engine.Definitions);

            if (leader.Category is UnitCategory.Summon or UnitCategory.Illusion ||
                leader.LeaderCategory is UnitLeaderCategory.Thief or UnitLeaderCategory.Rod ||
                army.MovementPoints <= 0 ||
                plan.GetFortificationAt(army.Position) is not null ||
                !OwnLandVisionCalculator.IsOwnLand(state, player, army.Position))
            {
                return false;
            }

            // No enemy army or city it could reach this turn (straight-line distance within its movement points, an
            // upper bound with no path search).
            int reach = engine.UnitStats.GetWorldStackStats(army).MaxMovementPoints;

            foreach (WorldStack other in state.Stacks.Values)
            {
                if (other.OwnerId != player.Id &&
                    DiplomacyCalculator.IsHostile(state, player.Id, other.OwnerId) &&
                    player.FogOfWar.Get(other.Position.X, other.Position.Y) &&
                    army.Position.GetDistance(other.Position) <= reach)
                {
                    return false;
                }
            }

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                WorldPlayerId? owner = FortificationCalculator.GetOwner(fortification);

                if (owner != player.Id &&
                    (owner is null || DiplomacyCalculator.IsHostile(state, player.Id, owner.Value)) &&
                    army.Position.GetDistance(FortificationCalculator.GetEntrance(fortification.Footprint)) <= reach)
                {
                    return false;
                }
            }

            return true;
        }

        // A ceremony on a free own-land tile next to the army whose neutral the army beats without losing a unit.
        private static WorldCastSpellCommand? FindCeremonyNextTo(
            WorldState state,
            WorldPlayer player,
            WorldStack army,
            WorldSpellDefinitionId spellId,
            WorldPlan plan,
            WorldAiContext context)
        {
            foreach (WorldPosition tile in Neighbours(army.Position))
            {
                if (!state.Map.IsValidPosition(tile) ||
                    plan.GetStackAt(tile) is not null ||
                    plan.GetFortificationAt(tile) is not null ||
                    !OwnLandVisionCalculator.IsOwnLand(state, player, tile))
                {
                    continue;
                }

                WorldCastSpellCommand command = new(spellId, new WorldSpellTarget(tile, Radius: 0)) { IsUpgradeCeremony = true };
                WorldState? after = context.Estimator.EstimateCommand(state, command);

                if (after is null)
                {
                    continue;
                }

                WorldStack? neutral = after.Stacks.Values.FirstOrDefault(stack => !state.Stacks.ContainsKey(stack.Id));

                if (neutral is null || neutral.Position.GetDistance(army.Position) != 1)
                {
                    continue;
                }

                BattleState battle = WorldCommandHelpers.CreateStackBattleState(after, after.Stacks[army.Id], neutral, context.Engine);
                WorldAiEstimator.BattleEstimate estimate = context.Estimator.EstimateBattle(battle);

                if (estimate.IsWinner && estimate.UnitsLost == 0)
                {
                    return command;
                }

                // The same neutral on another tile is just as strong: try the next (weaker) spell instead.
                return null;
            }

            return null;
        }

        private static IEnumerable<WorldPosition> Neighbours(WorldPosition center)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx != 0 || dy != 0)
                    {
                        yield return new WorldPosition(center.X + dx, center.Y + dy);
                    }
                }
            }
        }
    }
}
