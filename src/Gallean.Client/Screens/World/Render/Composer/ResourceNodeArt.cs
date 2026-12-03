namespace Gallean.Client;

internal static class ResourceNodeArt
{
    // Gallean Upgrade (docs/mine-level-art.md): gold mines show their level, or the "upgrading" sprite of the
    // current level while an upgrade runs (also when paused). Packs without level art (base pack only, upstream
    // pack) fall back to the original crystal/gold sprite. Mana sources keep their single sprite.
    public static AssetAnimationKey.Crystal GetAssetKey(WorldResourceNode node, IAssetMetadataProvider assets)
    {
        AssetAnimationKey.Crystal baseKey = new(node.ResourceType);

        if (node.ResourceType != WorldResourceType.Gold)
        {
            return baseKey;
        }

        AssetAnimationKey.Crystal levelKey = new(node.ResourceType, node.Level, IsUpgrading: node.Upgrade is not null);

        if (assets.GetOptionalAnimationMetadata(levelKey) is not null)
        {
            return levelKey;
        }

        if (levelKey.IsUpgrading)
        {
            AssetAnimationKey.Crystal plainLevelKey = new(node.ResourceType, node.Level);

            if (assets.GetOptionalAnimationMetadata(plainLevelKey) is not null)
            {
                return plainLevelKey;
            }
        }

        return baseKey;
    }
}
