using System.Collections.Immutable;
using CommandResult = Gallean.Engine.ICommandResult<Gallean.Engine.WorldCommandError, Gallean.Engine.WorldEvent, Gallean.Engine.WorldGetArmyListCommand.Result>;

namespace Gallean.Engine;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): one row per army of the player, with the numbers the world map's
// army list shows that the client can't compute itself (leadership is engine-internal).
public sealed record WorldGetArmyListCommand(WorldPlayerId PlayerId) : IWorldCommand<WorldGetArmyListCommand.Result>
{
    public sealed record Army(
        WorldStackId StackId,
        int OccupiedLeadership,
        int Leadership,
        int AliveUnits,
        int Units,
        WorldResourceSet ItemValue);

    public sealed record Result(ImmutableArray<Army> Armies)
    {
        public bool Equals(Result? other)
        {
            return other is not null && Armies.SequenceEqual(other.Armies);
        }

        public override int GetHashCode()
        {
            HashCode hash = new();

            foreach (Army army in Armies)
            {
                hash.Add(army);
            }

            return hash.ToHashCode();
        }
    }

    public CommandResult Execute(WorldState state, IEngineContext context)
    {
        ImmutableArray<Army>.Builder armies = ImmutableArray.CreateBuilder<Army>();

        foreach (WorldStack stack in state.Stacks.Values)
        {
            if (stack.OwnerId != PlayerId)
            {
                continue;
            }

            int alive = 0;
            int units = 0;

            foreach ((WorldUnit unit, _) in stack.Units.GetUnits())
            {
                units++;

                if (unit.IsAlive)
                {
                    alive++;
                }
            }

            armies.Add(new Army(
                stack.Id,
                StackCalculator.GetOccupiedLeadership(stack.Units, context.Definitions),
                StackCalculator.GetTotalLeadership(stack.Units, context.Definitions),
                alive,
                units,
                GetItemValue(stack, context.Definitions)));
        }

        return CommandResult.Success(new Result(armies.ToImmutable()), []);
    }

    // Every item the army carries: the bag and the leader's equipped items (equipping moves an item out of the bag).
    internal static WorldResourceSet GetItemValue(WorldStack stack, IGameDefinitionProvider definitions)
    {
        int gold = 0, death = 0, rune = 0, life = 0, infernal = 0, grove = 0;

        foreach (WorldItem item in stack.Inventory.Items.Concat(stack.Equipment.Items.Values))
        {
            WorldResourceSet value = definitions.GetItem(item.DefinitionId).Value;
            gold += value.Gold;
            death += value.DeathMana;
            rune += value.RuneMana;
            life += value.LifeMana;
            infernal += value.InfernalMana;
            grove += value.GroveMana;
        }

        return new WorldResourceSet(gold, death, rune, life, infernal, grove);
    }
}
