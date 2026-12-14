using System.Runtime.CompilerServices;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderComposer
{
    private static class MapFeatures
    {
        // Every forest of a map as its tree object, built once per map: The War of the Ring has 124k forest tiles among a
        // million, and a step that revealed a tile scanned them all and made a new object for each visible one.
        // The keys carry the mod ID, so a map shown for another mod gets its own objects.
        private static readonly ConditionalWeakTable<WorldMap, ForestObjects> Forests = new();

        private sealed record ForestObjects(ModId? ModId, MapTileFeature[] Objects);

        public readonly record struct Input(WorldMap Map);

        public static IReadOnlyList<MapObject> Build(Input input, ModId? modId)
        {
            if (Forests.TryGetValue(input.Map, out ForestObjects? cached) && cached.ModId == modId)
            {
                return cached.Objects;
            }

            MapTileFeature[] forests = FindForests(input.Map, modId);
            Forests.AddOrUpdate(input.Map, new ForestObjects(modId, forests));

            return forests;
        }

        private static MapTileFeature[] FindForests(WorldMap map, ModId? modId)
        {
            List<MapTileFeature> forests = [];

            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    WorldPosition position = new(x, y);
                    WorldMapCell cell = map.GetCellAt(position);

                    if (cell.Feature == WorldMapFeature.Forest)
                    {
                        forests.Add(new MapTileFeature(
                            position,
                            GetDepth(position, Layer.Trees),
                            new AssetSpriteKey.Tree(cell.Terrain, cell.FeatureVariant.Value) { ModId = modId }));
                    }
                }
            }

            return [.. forests];
        }
    }
}
