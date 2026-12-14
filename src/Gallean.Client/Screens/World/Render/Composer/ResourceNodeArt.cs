using SkiaSharp;

namespace Gallean.Client;

internal static class ResourceNodeArt
{
    // Gallean Upgrade (docs/mine-level-art.md): what a mana source shows while an upgrade runs (also when paused):
    // the next level as a ghost (null when the pack has no level art), its opacity, and the colour of the rune ring.
    public sealed record Growth(AssetAnimationKey.Crystal? NextKey, double Progress, SKColor RingColor);

    // Gallean Upgrade (docs/mine-level-art.md): every resource node shows its level (crystal/<type>/<level>); gold
    // mines show the "upgrading" sprite of the current level while an upgrade runs (also when paused). Mana sources
    // have no upgrading sprite: the client draws their growth effect (GetGrowth). Packs without level art (base pack
    // only, upstream pack) fall back to the original crystal/<type> sprite.
    public static AssetAnimationKey.Crystal GetAssetKey(WorldResourceNode node, IAssetMetadataProvider assets, ModId? modId)
    {
        AssetAnimationKey.Crystal baseKey = new(node.ResourceType) { ModId = modId };
        bool isUpgrading = node.ResourceType == WorldResourceType.Gold && node.Upgrade is not null;
        AssetAnimationKey.Crystal levelKey = new(node.ResourceType, node.Level, IsUpgrading: isUpgrading) { ModId = modId };

        if (assets.GetOptionalAnimationMetadata(levelKey) is not null)
        {
            return levelKey;
        }

        if (levelKey.IsUpgrading)
        {
            AssetAnimationKey.Crystal plainLevelKey = new(node.ResourceType, node.Level) { ModId = modId };

            if (assets.GetOptionalAnimationMetadata(plainLevelKey) is not null)
            {
                return plainLevelKey;
            }
        }

        return baseKey;
    }

    // Null for gold mines (they have upgrading sprites) and for nodes without an upgrade, so only mana sources with a
    // running or paused upgrade pay for the effect.
    public static Growth? GetGrowth(WorldResourceNode node, IAssetMetadataProvider assets, ModId? modId)
    {
        if (node.ResourceType == WorldResourceType.Gold || node.Upgrade is not { } upgrade)
        {
            return null;
        }

        double progress = upgrade.TotalTurns <= 0 ? 0 : Math.Clamp(upgrade.TurnsDone / (double)upgrade.TotalTurns, 0, 1);
        AssetAnimationKey.Crystal nextKey = new(node.ResourceType, upgrade.TargetLevel) { ModId = modId };

        return new Growth(
            assets.GetOptionalAnimationMetadata(nextKey) is not null ? nextKey : null,
            progress,
            GetRingColor(node.ResourceType));
    }

    public static SKColor GetRingColor(WorldResourceType type)
    {
        return type switch
        {
            WorldResourceType.DeathMana => new SKColor(150, 230, 120),
            WorldResourceType.InfernalMana => new SKColor(255, 110, 40),
            WorldResourceType.LifeMana => new SKColor(255, 215, 90),
            WorldResourceType.GroveMana => new SKColor(110, 230, 110),
            _ => new SKColor(140, 210, 255)
        };
    }
}
