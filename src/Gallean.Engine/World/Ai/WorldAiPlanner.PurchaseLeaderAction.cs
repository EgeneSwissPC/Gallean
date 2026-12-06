namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    private sealed partial record PurchaseLeaderAction(WorldAiContext Context, int Priority) : AbstractEconomyAction(Context, Priority)
    {
        private enum LeaderRole
        {
            Fighter,
            Explorer,
            Rod,
            Thief,
            Courier
        }

        protected override WorldResourceSet OvercommitLimit => new(Context.Profile.LeaderOvercommitGold, 0, 0, 0, 0, 0);

        public override WorldAiActionPlan? Plan(WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
        {
            WorldPlan plan = WorldPlan.For(state);
            WorldCapital? capital = plan.GetCapital(playerId);

            if (capital is null)
            {
                return null;
            }

            if (plan.GetStackAt(capital.Entrance) is not null)
            {
                return null;
            }

            WorldPlayer player = state.Players[playerId];
            IReadOnlyList<(UnitDefinition Leader, int OwnedStacks)> wanted = [.. EnumerateWantedLeaders(state, playerId)];

            foreach ((UnitDefinition leader, int ownedStacks) in wanted)
            {
                WorldPurchaseLeaderCommand command = new(capital.Id, leader.Id);
                int score = ScorePurchase(leader, player, ownedStacks);

                if (score > 0 && !command.Execute(state, Context.Engine).Failed)
                {
                    return MakePlan(score, command, memory);
                }
            }

            foreach ((UnitDefinition leader, int ownedStacks) in wanted)
            {
                WorldPurchaseLeaderCommand command = new(capital.Id, leader.Id);
                WorldCommandResult commandResult = command.Execute(state, Context.Engine);
                int score = ScorePurchase(leader, player, ownedStacks);

                if (score > 0 &&
                    commandResult.Error is WorldCommandError.InsufficientResources &&
                    CanOvercommit(player, leader.PurchaseCost) &&
                    (!Context.Profile.WaitForFreeCapital || plan.GetStackAt(capital.Entrance) is null))
                {
                    return MakePlan(score, command, memory);
                }
            }

            return null;
        }

        private static int ScorePurchase(UnitDefinition leader, WorldPlayer player, int ownedStacks)
        {
            List<UtilityScore.Consideration> considerations =
            [
                Considerations.Affordability(leader, player),
                Considerations.Reserve(leader, player),
                Considerations.Repetition(leader, player, ownedStacks)
            ];

            return UtilityScore.Combine(considerations);
        }

        private IEnumerable<(UnitDefinition Leader, int OwnedStacks)> EnumerateWantedLeaders(WorldState state, WorldPlayerId playerId)
        {
            WorldRaceDefinition race = Context.Engine.Definitions.GetRace(state.Players[playerId].Race);
            Dictionary<LeaderRole, int> stacksByRole = CountStacksByRole(state, playerId);
            // Gallean Upgrade: only profiles with MaxCouriers hire the Courier (docs/courier-leader.md phase 2). For the
            // others he is filtered before the shuffle, so Classic draws the same random numbers as upstream.
            UnitDefinitionId[] leaderIds = Context.Profile.MaxCouriers > 0
                ? [.. race.Leaders]
                : [.. race.Leaders.Where(id => GetLeaderDefinition(id).LeaderCategory != UnitLeaderCategory.Courier)];

            Context.Engine.Random.Shuffle(leaderIds);

            foreach (UnitDefinitionId leaderId in leaderIds.OrderBy(GetLeaderOrder))
            {
                UnitDefinition leader = GetLeaderDefinition(leaderId);
                LeaderRole? role = GetLeaderRole(leader.LeaderCategory);

                if (role is not null)
                {
                    int count = stacksByRole.GetValueOrDefault(role.Value);

                    if (count < GetLeaderQuota(state, playerId, role.Value) + GetSpendingExtraLeaders(state.Players[playerId], role.Value))
                    {
                        yield return (leader, count);
                    }
                }
            }
        }

        private UnitDefinition GetLeaderDefinition(UnitDefinitionId id)
        {
            return Context.Engine.Definitions.GetUnit(id);
        }

        private int GetLeaderOrder(UnitDefinitionId id)
        {
            UnitDefinition leader = GetLeaderDefinition(id);

            return leader.LeaderCategory switch
            {
                UnitLeaderCategory.Fighter => 0,
                UnitLeaderCategory.Mage => 0,
                UnitLeaderCategory.Rod => 1,
                UnitLeaderCategory.Explorer => 2,
                UnitLeaderCategory.Thief => 3,
                UnitLeaderCategory.Courier or null => 4
            };
        }

        private static LeaderRole? GetLeaderRole(UnitLeaderCategory? category)
        {
            return category switch
            {
                UnitLeaderCategory.Fighter => LeaderRole.Fighter,
                UnitLeaderCategory.Mage => LeaderRole.Fighter,
                UnitLeaderCategory.Explorer => LeaderRole.Explorer,
                UnitLeaderCategory.Rod => LeaderRole.Rod,
                UnitLeaderCategory.Thief => LeaderRole.Thief,
                UnitLeaderCategory.Courier => LeaderRole.Courier,
                _ => null
            };
        }

        // Gallean Upgrade, overflow spending: while gold is near the cap, two more fighting armies and one more
        // rod planter than Classic's quota.
        // Phase 2b: one more rod planter while a mana for the next level 3 spell is missing (our AIs only).
        private int GetSpendingExtraLeaders(WorldPlayer player, LeaderRole role)
        {
            int extra = 0;

            if (WorldAiSpending.IsGoldSpending(Context.Profile, player, Context.Engine.Globals))
            {
                extra += role switch
                {
                    LeaderRole.Fighter => 2,
                    LeaderRole.Rod => 1,
                    _ => 0
                };
            }

            if (role == LeaderRole.Rod && WorldAiSpending.GetNeededMana(Context.Profile, player, Context.Engine).Count > 0)
            {
                extra += 1;
            }

            return extra;
        }

        private int GetLeaderQuota(WorldState state, WorldPlayerId playerId, LeaderRole role)
        {
            return role switch
            {
                LeaderRole.Fighter => CountFortifications(state, playerId),
                LeaderRole.Explorer => 1,
                LeaderRole.Rod => 1,
                LeaderRole.Thief => 1,
                LeaderRole.Courier => Context.Profile.MaxCouriers
            };
        }

        private static int CountFortifications(WorldState state, WorldPlayerId playerId)
        {
            int count = 0;

            foreach (WorldFortification fortification in state.Fortifications.Values)
            {
                if (fortification.Owner == playerId)
                {
                    count++;
                }
            }

            return count;
        }

        private Dictionary<LeaderRole, int> CountStacksByRole(WorldState state, WorldPlayerId playerId)
        {
            Dictionary<LeaderRole, int> counts = [];

            foreach (WorldStack stack in state.Stacks.Values)
            {
                if (stack.OwnerId == playerId && stack is { Order: WorldStackOrder.Normal, AiIgnore: false })
                {
                    (WorldUnit _, GridPosition _, UnitDefinition leaderDefinition) = stack.GetLeader(Context.Engine.Definitions);
                    LeaderRole? role = GetLeaderRole(leaderDefinition.LeaderCategory);

                    if (role is not null)
                    {
                        counts[role.Value] = counts.GetValueOrDefault(role.Value) + 1;
                    }
                }
            }

            return counts;
        }
    }
}
