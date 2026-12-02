namespace Gallean.Engine.Contracts;

public sealed record WorldResourceNode(
    WorldResourceNodeId Id,
    WorldPosition Position,
    WorldResourceType ResourceType,
    int AiPriority)
{
    // Gallean Upgrade, mine upgrades on large maps (docs/large-map-economy.md): level 1-5. Saved; old saves load as 1.
    public int Level { get; init; } = 1;

    // The upgrade to the next level in progress (or paused after a capture); null = none.
    public WorldResourceNodeUpgrade? Upgrade { get; init; }
}

/// <summary>
/// Gallean Upgrade: a mine upgrade to <paramref name="TargetLevel"/> run by <paramref name="PlayerId"/> (who paid).
/// It advances one turn at that player's turn start. When the mine's land gets another owner it is
/// <paramref name="Paused"/>; turns done are kept and the next owner who pays the remaining share runs it.
/// </summary>
public sealed record WorldResourceNodeUpgrade(
    WorldPlayerId PlayerId,
    int TargetLevel,
    int TurnsDone,
    int TotalTurns,
    bool Paused);
