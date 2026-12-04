using System.Collections.Immutable;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderComposer
{
    private static class ResourceNodes
    {
        public readonly record struct Input(
            ImmutableSortedDictionary<WorldResourceNodeId, WorldResourceNode> ResourceNodes);

        public static IReadOnlyList<MapObject> Build(Input input, IAssetMetadataProvider assets)
        {
            List<MapObject> objects = [];

            foreach (WorldResourceNode node in input.ResourceNodes.Values)
            {
                objects.Add(new ResourceNode(
                    node.Position,
                    GetDepth(node.Position, Layer.Crystals),
                    ResourceNodeArt.GetAssetKey(node, assets))
                {
                    Growth = ResourceNodeArt.GetGrowth(node, assets)
                });
            }

            return objects;
        }
    }
}
