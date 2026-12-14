using System.Collections.Immutable;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderComposer
{
    private static class ResourceNodes
    {
        public readonly record struct Input(
            ImmutableSortedDictionary<WorldResourceNodeId, WorldResourceNode> ResourceNodes);

        public static IReadOnlyList<MapObject> Build(Input input, IAssetMetadataProvider assets, ModId? modId)
        {
            List<MapObject> objects = [];

            foreach (WorldResourceNode node in input.ResourceNodes.Values)
            {
                objects.Add(new ResourceNode(
                    node.Position,
                    GetDepth(node.Position, Layer.Crystals),
                    ResourceNodeArt.GetAssetKey(node, assets, modId))
                {
                    Growth = ResourceNodeArt.GetGrowth(node, assets, modId)
                });
            }

            return objects;
        }
    }
}
