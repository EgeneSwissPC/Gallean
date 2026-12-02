namespace Gallean.Engine;

// Gallean Upgrade: mine upgrades on large maps (docs/large-map-economy.md).
public sealed record WorldResourceNodeUpgradeProgressedEvent(
    WorldResourceNodeId NodeId,
    int TurnsDone) : WorldEvent
{
    public override TResult Accept<TContext, TResult>(IWorldEventVisitor<TContext, TResult> visitor, TContext context)
    {
        return visitor.Visit(this, context);
    }
}
