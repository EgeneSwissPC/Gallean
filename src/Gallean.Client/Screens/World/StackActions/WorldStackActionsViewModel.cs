using Gallean.Common;
using Gallean.Engine;

namespace Gallean.Client;

internal sealed record WorldStackActionsViewModel(IReadOnlyList<WorldStackActionItemViewModel> Items)
{
    public bool Equals(WorldStackActionsViewModel? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Items.SequenceEqual(other.Items);
    }

    public bool HasItems => Items.Count > 0;

    public static WorldStackActionsViewModel Create(
        WorldState world,
        WorldStack stack,
        IGameDefinitionProvider definitions,
        IUnitStatsProvider stats,
        WorldGetRodInfoCommand.Result? rodInfo,
        bool canUseSpellItems,
        bool hasMoveOrder = false)
    {
        (WorldUnit leader, GridPosition _, UnitDefinition _) = stack.GetLeader(definitions);
        LeaderAbility leaderAbilities = stats.GetWorldUnitAbilities(leader);

        List<WorldStackActionItemViewModel> items = [];

        if (HasOwnAdjacentStack(world, stack))
        {
            // Gallean Upgrade (v0.21.0 merge Q3): X cancels an army's order first, so Exchange shows no key then.
            items.Add(new WorldStackActionItemViewModel(Tr("Exchange"), IconMoniker.Exchange, hasMoveOrder ? string.Empty : Tr("X"), IsAvailable: true, IsHighlighted: true, new WorldStackAction.Exchange(stack.Id)));
        }

        if (stack.PendingLeaderUpgrades > 0)
        {
            items.Add(new WorldStackActionItemViewModel(Tr("Learn a new ability ({0})", stack.PendingLeaderUpgrades), IconMoniker.LearnAbility, Tr("L"), IsAvailable: true, IsHighlighted: true, new WorldStackAction.LearnAbility(stack.Id)));
        }

        if (canUseSpellItems)
        {
            // Gallean Upgrade (v0.21.0 merge Q3): I is our Cities list.
            items.Add(new WorldStackActionItemViewModel(Tr("Scrolls and staffs"), IconMoniker.Magic, Tr("Shift+I"), IsAvailable: true, IsHighlighted: false, new WorldStackAction.SpellItems(stack.Id)));
        }

        if (leaderAbilities.HasFlag(LeaderAbility.Rod))
        {
            bool canPlant = rodInfo is not null && rodInfo.PlantPositions.Length > 0;
            bool canDestroy = rodInfo is not null && rodInfo.RemovePositions.Length > 0;

            // Gallean Upgrade (v0.21.0 merge Q3): R plants only while planting is possible, else it is our auto rod.
            items.Add(new WorldStackActionItemViewModel(Tr("Plant rod"), IconMoniker.PlantRod, canPlant ? Tr("R") : string.Empty, canPlant, IsHighlighted: false, new WorldStackAction.CreateRod(stack.Id)));
            items.Add(new WorldStackActionItemViewModel(Tr("Destroy rod"), IconMoniker.DestroyRod, Tr("Shift+R"), canDestroy, canDestroy, new WorldStackAction.DestroyRod(stack.Id)));
        }

        return new WorldStackActionsViewModel(items);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();

        hash.AddSequence(Items);

        return hash.ToHashCode();
    }

    private static bool HasOwnAdjacentStack(WorldState world, WorldStack stack)
    {
        foreach (WorldStack other in world.Stacks.Values)
        {
            if (other.Id != stack.Id && other.OwnerId == stack.OwnerId && stack.Position.IsAdjacentTo(other.Position))
            {
                return true;
            }
        }

        return false;
    }
}
