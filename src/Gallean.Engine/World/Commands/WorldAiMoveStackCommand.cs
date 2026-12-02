using Gallean.Common;

namespace Gallean.Engine;

internal sealed record WorldAiMoveStackCommand(WorldStackId StackId, WorldPosition TargetPosition) : AbstractWorldMoveStackCommand(StackId, TargetPosition)
{
    // Gallean Upgrade (parallel army planning, docs/ai-parallel-planning.md): the path found when the plan was made,
    // set only on kept plans whose army, path and surroundings didn't change since, so the move needs no new search.
    // Null (Classic, and every fresh plan) = search as usual.
    public WorldPath? KeptPath { get; init; }

    private protected override ImmutableBitmap? GetFogOfWar(WorldState state, WorldStack stack)
    {
        return stack.Order.Accept(WorldAiFogOfWarVisitor.Instance, state.Players[stack.OwnerId]);
    }

    private protected override WorldPath? FindPath(
        WorldPlan plan,
        WorldStack stack,
        ImmutableBitmap? fogOfWar,
        WorldMovementCalculator.MovementProfile profile,
        WorldMovementLimit limit)
    {
        if (KeptPath is { Segments: [var first, ..] } && first.Start == stack.Position && KeptPath.Segments[^1].End == TargetPosition)
        {
            return KeptPath;
        }

        return base.FindPath(plan, stack, fogOfWar, profile, limit);
    }

    // The path this move takes in the given state (the same search Execute does), or null when it has none.
    internal WorldPath? FindPath(WorldState state, IEngineContext context)
    {
        if (!state.Stacks.TryGetValue(StackId, out WorldStack? stack) || !state.Map.IsValidPosition(TargetPosition))
        {
            return null;
        }

        WorldMovementCalculator.MovementProfile profile = WorldMovementCalculator.GetMovementProfile(stack, context.Definitions);
        StackStats stackStats = context.UnitStats.GetWorldStackStats(stack);
        WorldMovementLimit limit = new(stack.MovementPoints, stackStats.MaxMovementPoints, TurnLimit: 1);

        return FindPath(WorldPlan.For(state), stack, GetFogOfWar(state, stack), profile, limit);
    }
}
