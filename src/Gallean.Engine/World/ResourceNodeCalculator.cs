namespace Gallean.Engine;

internal static class ResourceNodeCalculator
{
    // Gallean Upgrade: on large maps the income depends on the mine's level and upgrade (MineUpgradeCalculator);
    // landOwner is the player who owns the mine's land.
    public static WorldResourceSet GetIncome(WorldResourceNode node, WorldPlayerId? landOwner, WorldState state, IEngineContext context)
    {
        return ForType(node.ResourceType, MineUpgradeCalculator.GetIncomeAmount(node, landOwner, state, context));
    }

    public static WorldResourceSet ForType(WorldResourceType type, int income)
    {
        return type switch
        {
            WorldResourceType.Gold => new WorldResourceSet(income, 0, 0, 0, 0, 0),
            WorldResourceType.DeathMana => new WorldResourceSet(0, income, 0, 0, 0, 0),
            WorldResourceType.RuneMana => new WorldResourceSet(0, 0, income, 0, 0, 0),
            WorldResourceType.LifeMana => new WorldResourceSet(0, 0, 0, income, 0, 0),
            WorldResourceType.InfernalMana => new WorldResourceSet(0, 0, 0, 0, income, 0),
            WorldResourceType.GroveMana => new WorldResourceSet(0, 0, 0, 0, 0, income)
        };
    }
}
