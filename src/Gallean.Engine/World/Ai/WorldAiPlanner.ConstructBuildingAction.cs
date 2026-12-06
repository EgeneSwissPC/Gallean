namespace Gallean.Engine;

internal sealed partial class WorldAiPlanner
{
    private sealed record ConstructBuildingAction(WorldAiContext Context, int Priority) : AbstractEconomyAction(Context, Priority)
    {
        private const int MaxBuildingsPerTurn = 1;

        public override WorldAiActionPlan? Plan(WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
        {
            if (memory.Turn.BuildingsConstructed >= MaxBuildingsPerTurn)
            {
                return null;
            }

            WorldPlayer player = state.Players[playerId];

            // Gallean Upgrade: only profiles with MaxCouriers build the Courier's building (docs/courier-leader.md,
            // phase 2); for the others it is filtered before ordering, so Classic sees exactly upstream's list.
            bool couriers = Context.Profile.MaxCouriers > 0;

            foreach (WorldPlayerBuildingDefinitionId buildingId in player.Buildings.Available
                         .Where(id => couriers || GetBuildingDefinition(id).Category != WorldPlayerBuildingCategory.Stable)
                         .OrderBy(GetBuildingOrder)
                         .ThenBy(id => GetBuildingDefinition(id).Category == WorldPlayerBuildingCategory.Stable))
            {
                if (GetBuildingDefinition(buildingId).Category == WorldPlayerBuildingCategory.Stable && !CanAffordCourierAfter(state, player, buildingId))
                {
                    continue;
                }

                WorldConstructBuildingCommand command = new(playerId, buildingId);

                if (!command.Execute(state, Context.Engine).Failed)
                {
                    WorldPlayerBuildingDefinition building = GetBuildingDefinition(buildingId);
                    int score = UtilityScore.InverseRatio(building.Cost.Gold, player.Resources.Gold).Score;

                    return MakePlan(score, command, memory);
                }
            }

            return null;
        }

        private WorldPlayerBuildingDefinition GetBuildingDefinition(WorldPlayerBuildingDefinitionId id)
        {
            return Context.Engine.Definitions.GetPlayerBuilding(id);
        }

        // Courier leader phase 2: the Courier's building only when the race has a Courier and the gold also covers
        // hiring him right after, so the AI doesn't sink 300 gold into a building it can't use for turns.
        private bool CanAffordCourierAfter(WorldState state, WorldPlayer player, WorldPlayerBuildingDefinitionId buildingId)
        {
            WorldRaceDefinition race = Context.Engine.Definitions.GetRace(player.Race);
            UnitDefinition? courier = race.Leaders
                .Select(Context.Engine.Definitions.GetUnit)
                .FirstOrDefault(leader => leader.LeaderCategory == UnitLeaderCategory.Courier);

            return courier is not null &&
                   player.Resources.Gold >= GetBuildingDefinition(buildingId).Cost.Gold + courier.PurchaseCost.Gold;
        }

        private int GetBuildingOrder(WorldPlayerBuildingDefinitionId id)
        {
            WorldPlayerBuildingDefinition building = GetBuildingDefinition(id);

            // Classic never sees Stable buildings (filtered above); for our AIs the Courier's building comes right
            // after the Guild (ThenBy above), before unit and spell buildings.
            return building.Category switch
            {
                WorldPlayerBuildingCategory.Heal => 0,
                WorldPlayerBuildingCategory.Guild => 1,
                WorldPlayerBuildingCategory.Stable => 1,
                WorldPlayerBuildingCategory.Unit => 2,
                WorldPlayerBuildingCategory.Spell => 3
            };
        }
    }
}
