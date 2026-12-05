namespace Gallean.Engine;

// Gallean Upgrade (docs/large-map-tower-restock.md): a mage tower got one new spell at a round start on a large map.
public sealed record WorldMageSpellRestockedEvent(
    WorldSiteId SiteId,
    WorldSpellDefinitionId SpellId) : WorldEvent
{
    public override TResult Accept<TContext, TResult>(IWorldEventVisitor<TContext, TResult> visitor, TContext context)
    {
        return visitor.Visit(this, context);
    }
}
