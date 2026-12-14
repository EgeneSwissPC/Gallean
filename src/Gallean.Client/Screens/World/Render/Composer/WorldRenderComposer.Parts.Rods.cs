using System.Collections.Immutable;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderComposer
{
    private static class Rods
    {
        public readonly record struct Input(
            ImmutableSortedDictionary<WorldRodId, WorldRod> Rods,
            PlayerRaces PlayerRaces);

        public static IReadOnlyList<MapObject> Build(Input input, ModId? modId)
        {
            List<MapObject> objects = [];

            foreach (WorldRod rod in input.Rods.Values)
            {
                objects.Add(new Rod(
                    rod.Position,
                    GetDepth(rod.Position, Layer.Rods),
                    new AssetSpriteKey.Rod(input.PlayerRaces[rod.OwnerId]) { ModId = modId }));
            }

            return objects;
        }
    }
}
