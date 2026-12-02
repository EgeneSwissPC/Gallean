namespace Gallean.Engine;

// Gallean Upgrade: mine upgrades on large maps (docs/large-map-economy.md).
public sealed record WorldResourceNodeUpgradeStartedEvent(
    WorldPlayerId PlayerId,
    WorldResourceNodeId NodeId,
    WorldResourceSet Cost,
    int TargetLevel,
    int TotalTurns) : WorldEvent
{
    public override TResult Accept<TContext, TResult>(IWorldEventVisitor<TContext, TResult> visitor, TContext context)
    {
        return visitor.Visit(this, context);
    }
}
