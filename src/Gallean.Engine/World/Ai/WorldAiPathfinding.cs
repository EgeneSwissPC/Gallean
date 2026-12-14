using Gallean.Common;

namespace Gallean.Engine;

internal sealed partial class WorldAiPathfinding(IEngineContext context)
{
    public WorldPathMap? GetPathMap(WorldState state, WorldStack stack, bool avoidBattles)
    {
        WorldPlan plan = WorldPlan.For(state);
        WorldPlayer player = state.Players[stack.OwnerId];
        ImmutableBitmap? fogOfWar = stack.Order.Accept(WorldAiFogOfWarVisitor.Instance, player);
        WorldMovementCalculator.MovementProfile profile = GetMovementProfile(stack);
        ImmutableBitmap? interceptingCells;

        if (avoidBattles)
        {
            interceptingCells = plan.GetInterceptingCells(stack, profile, context.Definitions);
        }
        else
        {
            interceptingCells = null;
        }

        return plan.GetPathMap(stack.Position, fogOfWar, profile, interceptingCells, context.Globals);
    }

    // Gallean Upgrade (AI speed): a path map that is only complete for the given targets. The search stops once all of
    // them are settled, so the paths to them are the ones a full search finds; on a 1024 map a full search costs
    // 80-250 ms. Returns null when no target has a position (no path can come out of the map either way).
    // avoidBattles works as in GetPathMap (the intercepting cells are part of the path-map cache key).
    public WorldPathMap? GetPathMapToTargets(WorldState state, WorldStack stack, IReadOnlyList<WorldAiTarget> targets, bool avoidBattles)
    {
        List<WorldPosition> positions = [];

        foreach (WorldAiTarget target in targets)
        {
            if (target.Accept(WorldAiTargetPositionVisitor.Instance, state) is WorldPosition position)
            {
                positions.Add(position);
            }
        }

        if (positions.Count == 0)
        {
            return null;
        }

        // Normal orders aim at every enemy, so the search would settle most of the map, and their move action needs the
        // whole map right after; on maps up to 192x192 (below the large-map rules) a full search is cheap. Both share one full map.
        if (stack.Order is WorldStackOrder.Normal || state.Map.Width * state.Map.Height <= LargeMapRules.MaxClassicMapSize * LargeMapRules.MaxClassicMapSize)
        {
            return GetPathMap(state, stack, avoidBattles);
        }

        WorldPlan plan = WorldPlan.For(state);
        WorldPlayer player = state.Players[stack.OwnerId];
        ImmutableBitmap? fogOfWar = stack.Order.Accept(WorldAiFogOfWarVisitor.Instance, player);
        WorldMovementCalculator.MovementProfile profile = GetMovementProfile(stack);
        ImmutableBitmap? interceptingCells = avoidBattles ? plan.GetInterceptingCells(stack, profile, context.Definitions) : null;

        return plan.GetPathMapToTargets(stack.Position, fogOfWar, profile, interceptingCells, context.Globals, positions);
    }

    // Gallean Upgrade (AI speed): a path map that is complete up to the cheapest of the targets (see
    // WorldPlan.GetPathMapToNearestTarget): enough to pick the target with the cheapest path exactly as on a full map.
    public WorldPathMap? GetPathMapToNearestTarget(WorldState state, WorldStack stack, IReadOnlyCollection<WorldPosition> targets, bool avoidBattles)
    {
        WorldPlan plan = WorldPlan.For(state);
        WorldPlayer player = state.Players[stack.OwnerId];
        ImmutableBitmap? fogOfWar = stack.Order.Accept(WorldAiFogOfWarVisitor.Instance, player);
        WorldMovementCalculator.MovementProfile profile = GetMovementProfile(stack);
        ImmutableBitmap? interceptingCells = avoidBattles ? plan.GetInterceptingCells(stack, profile, context.Definitions) : null;

        return plan.GetPathMapToNearestTarget(stack.Position, fogOfWar, profile, interceptingCells, context.Globals, targets);
    }

    public static List<WorldPosition> GetPositions(WorldState state, IEnumerable<WorldAiTarget> targets)
    {
        List<WorldPosition> positions = [];

        foreach (WorldAiTarget target in targets)
        {
            if (target.Accept(WorldAiTargetPositionVisitor.Instance, state) is WorldPosition position)
            {
                positions.Add(position);
            }
        }

        return positions;
    }

    public WorldPosition? FindMoveTowardCell(
        WorldState state,
        WorldStack stack,
        WorldPathMap pathMap,
        WorldPosition target,
        bool avoidBattles)
    {
        WorldMovementLimit movementLimit = new(
            stack.MovementPoints,
            context.UnitStats.GetWorldStackStats(stack).MaxMovementPoints,
            TurnLimit: 1);

        if (!pathMap.TryGetPath(target, movementLimit, out WorldPath? path))
        {
            return null;
        }

        for (int count = path.Segments.Length; count >= 1; count--)
        {
            WorldPosition candidate = path.Positions[count - 1];

            WorldCommandResult commandResult = new WorldAiMoveStackCommand(stack.Id, candidate, avoidBattles).Execute(state, context);
            if (!commandResult.Failed)
            {
                PathTraversalCalculator.TraversalInfo traversal = GetTraversalInfo(state, stack, path.Truncate(count));

                if (CanEndMove(traversal.Encounter, target))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public PathTraversalCalculator.TraversalInfo GetTraversalInfo(WorldState state, WorldStack stack, WorldPath path)
    {
        return PathTraversalCalculator.Calculate(state, stack, path, GetMovementProfile(stack), context);
    }

    public IReadOnlyList<TargetPath> GetTargetPaths(
        WorldState state,
        WorldStack stack,
        WorldPathMap pathMap,
        IEnumerable<WorldAiTarget> targets)
    {
        StackStats stackStats = context.UnitStats.GetWorldStackStats(stack);
        WorldMovementLimit movementLimit = new(stack.MovementPoints, stackStats.MaxMovementPoints, TurnLimit: int.MaxValue);
        List<TargetPath> result = [];

        foreach (WorldAiTarget target in targets)
        {
            WorldPosition? position = target.Accept(WorldAiTargetPositionVisitor.Instance, state);

            if (position is not null && pathMap.TryGetPath(position.Value, movementLimit, out WorldPath? path))
            {
                result.Add(new TargetPath(target, position.Value, path));
            }
        }

        return result;
    }

    private static bool CanEndMove(PathTraversalCalculator.Encounter? encounter, WorldPosition target)
    {
        return encounter switch
        {
            null => true,
            PathTraversalCalculator.Encounter.Bag => true,
            PathTraversalCalculator.Encounter.Thief => encounter.Position == target,
            PathTraversalCalculator.Encounter.Site => true,
            PathTraversalCalculator.Encounter.Rod => true,
            PathTraversalCalculator.Encounter.Battle => false
        };
    }

    private WorldMovementCalculator.MovementProfile GetMovementProfile(WorldStack stack)
    {
        return WorldMovementCalculator.GetMovementProfile(stack, context.Definitions);
    }
}
