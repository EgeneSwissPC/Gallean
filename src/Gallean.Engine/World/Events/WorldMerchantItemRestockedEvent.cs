namespace Gallean.Engine;

// Gallean Upgrade (docs/large-map-shop-restock.md): a merchant got one new item at a round start on a large map.
public sealed record WorldMerchantItemRestockedEvent(
    WorldSiteId SiteId,
    ItemDefinitionId ItemId) : WorldEvent
{
    public override TResult Accept<TContext, TResult>(IWorldEventVisitor<TContext, TResult> visitor, TContext context)
    {
        return visitor.Visit(this, context);
    }
}
