namespace Gallean.Engine;

internal partial class WorldEngine
{
    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldMerchantItemRestockedEvent ev, WorldState state)
    {
        WorldMerchantSite site = (WorldMerchantSite)state.Sites[ev.SiteId];
        WorldMerchantSite updatedSite = site.Add(ev.ItemId);

        return state with { Sites = state.Sites.SetItem(updatedSite.Id, updatedSite) };
    }
}
