using System.Collections.Immutable;

namespace Gallean.Engine;

// Gallean Upgrade (map editor): the stack info of an army that is not on the map (the editor's stand-in stack), for
// the leader panel's "Units" row.
public static class MapEditorStackInfo
{
    public static WorldGetStackInfoCommand.Result Create(UnitGrid<WorldUnit> units, IGameDefinitionProvider definitions)
    {
        return new WorldGetStackInfoCommand.Result(
            ImmutableArray<WorldUnitActionInfo>.Empty,
            StackCalculator.GetOccupiedLeadership(units, definitions),
            StackCalculator.GetTotalLeadership(units, definitions));
    }
}
