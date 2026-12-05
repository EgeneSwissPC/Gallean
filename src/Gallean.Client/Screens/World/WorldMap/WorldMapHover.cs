using Avalonia;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): the one-line label under the cursor on the world map. It only
// looks at the minimap's markers, which hold just what the player has explored (armies: what they can see), so the
// label can't name anything the fog hides.
internal static class WorldMapHover
{
    // Extra pixels around a marker's drawn shape that still count as pointing at it.
    private const double Slack = 4.0;

    // Half sizes of the drawn shapes (MinimapRenderer), before the overlay's marker scale.
    private static double GetReach(MinimapState.MarkerType type)
    {
        return type switch
        {
            MinimapState.MarkerType.Capital => 8.0,
            MinimapState.MarkerType.City => 5.5,
            MinimapState.MarkerType.Ruin => 3.25,
            MinimapState.MarkerType.Resource => 3.75,
            _ => 2.5
        };
    }

    // Which marker wins when several are equally near (an army inside a city: the city).
    private static int GetPriority(MinimapState.MarkerType type)
    {
        return type switch
        {
            MinimapState.MarkerType.Capital => 0,
            MinimapState.MarkerType.City => 1,
            MinimapState.MarkerType.Stack => 2,
            MinimapState.MarkerType.Ruin => 3,
            MinimapState.MarkerType.Site => 4,
            _ => 5
        };
    }

    // The marker under the point: the nearest one whose shape (or, zoomed in, whose tile) is within reach.
    public static MinimapState.Marker? HitTest(IReadOnlyList<MinimapState.Marker> markers, MinimapLayout layout, Point point, double markerScale)
    {
        MinimapState.Marker? best = null;
        double bestDistance = double.MaxValue;

        foreach (MinimapState.Marker marker in markers)
        {
            Point center = layout.CellToScreen(marker.Position.X, marker.Position.Y);
            double distance = Math.Sqrt((center.X - point.X) * (center.X - point.X) + (center.Y - point.Y) * (center.Y - point.Y));
            double reach = Math.Max(GetReach(marker.Type) * markerScale + Slack, layout.HalfHeight);

            if (distance > reach)
            {
                continue;
            }

            if (best is null || distance < bestDistance - 0.5 || (Math.Abs(distance - bestDistance) <= 0.5 && GetPriority(marker.Type) < GetPriority(best.Type)))
            {
                best = marker;
                bestDistance = Math.Min(distance, bestDistance);
            }
        }

        return best;
    }

    // The label for a marker, or null when the object isn't there any more (the marker is from an older snapshot).
    public static string? Describe(
        MinimapState.Marker marker,
        WorldState state,
        WorldPlayerId viewPlayerId,
        IGameDefinitionProvider definitions,
        IGameTextProvider texts)
    {
        WorldPlan plan = WorldPlan.For(state);

        switch (marker.Type)
        {
            case MinimapState.MarkerType.Capital when plan.GetFortificationAt(marker.Position) is WorldCapital capital:
                return Tr("{0} – capital, {1}", texts.GetScenarioText(capital.NameTextId), FormatOwner(state, capital.OwnerId, definitions, texts));

            case MinimapState.MarkerType.City when plan.GetFortificationAt(marker.Position) is WorldCity city:
                return Tr("{0} – {1}", texts.GetScenarioText(city.NameTextId), FormatOwner(state, city.OwnerId, definitions, texts));

            case MinimapState.MarkerType.Ruin when plan.GetFortificationAt(marker.Position) is WorldRuin ruin:
                return ruin.LooterId is null
                    ? Tr("{0} – ruin", texts.GetScenarioText(ruin.NameTextId))
                    : Tr("{0} – plundered ruin", texts.GetScenarioText(ruin.NameTextId));

            case MinimapState.MarkerType.Site when plan.GetSiteAt(marker.Position) is { } site:
                return Tr("{0} – {1}", texts.GetScenarioText(site.TitleTextId), WorldTileInfoViewModel.FormatSiteType(site));

            case MinimapState.MarkerType.Resource when plan.GetResourceNodeAt(marker.Position) is { } node:
            {
                string title = WorldTileInfoViewModel.FormatResourceNodeTitle(node.ResourceType);

                return plan.GetLandOwner(node.Position) is { } owner ? Tr("{0} – {1}", title, FormatOwner(state, owner, definitions, texts)) : title;
            }

            case MinimapState.MarkerType.Stack when plan.GetStackAt(marker.Position) is { } stack:
                if (stack.OwnerId == viewPlayerId)
                {
                    (WorldUnit leader, _, _) = stack.GetLeader(definitions);

                    return Tr("{0} – your army", UnitNameResolver.Resolve(leader, definitions, texts));
                }

                return Tr("Army – {0}", FormatOwner(state, stack.OwnerId, definitions, texts));

            default:
                return null;
        }
    }

    private static string FormatOwner(WorldState state, WorldPlayerId ownerId, IGameDefinitionProvider definitions, IGameTextProvider texts)
    {
        return WorldPlayerFormatter.FormatRaceName(definitions, texts, state.Players[ownerId]);
    }
}
