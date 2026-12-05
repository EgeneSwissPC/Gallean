using CommandResult = Gallean.Engine.ICommandResult<Gallean.Engine.WorldCommandError, Gallean.Engine.WorldEvent, bool>;

namespace Gallean.Engine;

// Gallean Upgrade (walk speed): read only, can this army of the current player still explore (is any hidden tile it
// could ever reach left)? The same answer as WorldGetAutoExploreTargetCommand's "not NothingLeft", without picking a
// target: the Explore button asks on every selection, and a full pick was 200-650 ms on the 1024 map.
public sealed record WorldCanAutoExploreCommand(WorldStackId StackId) : IWorldCommand<bool>
{
    public CommandResult Execute(WorldState state, IEngineContext context)
    {
        if (!WorldCommandHelpers.TryGetCurrentPlayerStack(state, StackId, out WorldStack? stack))
        {
            return CommandResult.Fail(WorldCommandError.StackNotFound);
        }

        return CommandResult.Success(AutoExploreCalculator.HasReachableHiddenLand(state, stack, context), []);
    }
}
