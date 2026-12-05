namespace Gallean.Engine;

internal partial class WorldEngine
{
    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldMageSpellRestockedEvent ev, WorldState state)
    {
        WorldMageSite site = (WorldMageSite)state.Sites[ev.SiteId];

        if (site.Spells.Contains(ev.SpellId))
        {
            return state;
        }

        WorldMageSite updatedSite = site with { Spells = site.Spells.Add(ev.SpellId) };

        return state with { Sites = state.Sites.SetItem(updatedSite.Id, updatedSite) };
    }
}
