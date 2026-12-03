namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/mine-level-art.md): gold mine level and "upgrading" sprites with fallback to crystal/gold.
public sealed class ResourceNodeArtTests
{
    private static readonly AssetAnimationMetadata Metadata = new(FrameCount: 1, Width: 4, Height: 4, OffsetX: 0, OffsetY: 0, TriggerFrame: null, SecondTriggerFrame: null);

    private static WorldResourceNode Node(WorldResourceType type, int level, WorldResourceNodeUpgrade? upgrade = null)
    {
        return new WorldResourceNode(new WorldResourceNodeId("r1"), new WorldPosition(1, 1), type, AiPriority: 3)
        {
            Level = level,
            Upgrade = upgrade
        };
    }

    private static IAssetMetadataProvider FullPack()
    {
        TestMetadataProviderBuilder builder = new();

        for (int level = 1; level <= 5; level++)
        {
            builder.WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, level), Metadata);

            if (level < 5)
            {
                builder.WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, level, IsUpgrading: true), Metadata);
            }
        }

        return builder.Build();
    }

    [Test]
    public void LevelKeyTest()
    {
        IAssetMetadataProvider assets = FullPack();

        using (Assert.EnterMultipleScope())
        {
            for (int level = 1; level <= 5; level++)
            {
                Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, level), assets).CanonicalId, Is.EqualTo($"crystal/gold/{level}"));
            }
        }
    }

    [Test]
    public void UpgradingKeyTest()
    {
        IAssetMetadataProvider assets = FullPack();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 3, TurnsDone: 1, TotalTurns: 4, Paused: false);
        WorldResourceNodeUpgrade paused = running with { Paused = true };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), assets).CanonicalId, Is.EqualTo("crystal/gold/2/upgrading"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, paused), assets).CanonicalId, Is.EqualTo("crystal/gold/2/upgrading"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 4, running with { TargetLevel = 5 }), assets).CanonicalId, Is.EqualTo("crystal/gold/4/upgrading"));
        }
    }

    [Test]
    public void FallbackTest()
    {
        IAssetMetadataProvider empty = new TestMetadataProviderBuilder().Build();
        IAssetMetadataProvider levelsOnly = new TestMetadataProviderBuilder()
            .WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, 2), Metadata)
            .Build();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 3, TurnsDone: 0, TotalTurns: 4, Paused: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 3), empty), Is.EqualTo(new AssetAnimationKey.Crystal(WorldResourceType.Gold)));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), empty), Is.EqualTo(new AssetAnimationKey.Crystal(WorldResourceType.Gold)));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), levelsOnly).CanonicalId, Is.EqualTo("crystal/gold/2"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 5), levelsOnly).CanonicalId, Is.EqualTo("crystal/gold"));
        }
    }

    [Test]
    public void ManaSourceKeepsKeyTest()
    {
        IAssetMetadataProvider assets = new TestMetadataProviderBuilder()
            .WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.GroveMana, 3), Metadata)
            .Build();

        Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.GroveMana, 3), assets).CanonicalId, Is.EqualTo("crystal/grove-mana"));
    }
}
