using SkiaSharp;

namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/mine-level-art.md): gold mine level and "upgrading" sprites with fallback to crystal/gold;
// mana source level sprites with fallback to crystal/<type> and their client-drawn growth effect.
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
            builder.WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, level) { ModId = null }, Metadata);

            if (level < 5)
            {
                builder.WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, level, IsUpgrading: true) { ModId = null }, Metadata);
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
                Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, level), assets, modId: null).CanonicalId, Is.EqualTo($"crystal/gold/{level}"));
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
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), assets, modId: null).CanonicalId, Is.EqualTo("crystal/gold/2/upgrading"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, paused), assets, modId: null).CanonicalId, Is.EqualTo("crystal/gold/2/upgrading"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 4, running with { TargetLevel = 5 }), assets, modId: null).CanonicalId, Is.EqualTo("crystal/gold/4/upgrading"));
        }
    }

    [Test]
    public void FallbackTest()
    {
        IAssetMetadataProvider empty = new TestMetadataProviderBuilder().Build();
        IAssetMetadataProvider levelsOnly = new TestMetadataProviderBuilder()
            .WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, 2) { ModId = null }, Metadata)
            .Build();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 3, TurnsDone: 0, TotalTurns: 4, Paused: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 3), empty, modId: null), Is.EqualTo(new AssetAnimationKey.Crystal(WorldResourceType.Gold) { ModId = null }));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), empty, modId: null), Is.EqualTo(new AssetAnimationKey.Crystal(WorldResourceType.Gold) { ModId = null }));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 2, running), levelsOnly, modId: null).CanonicalId, Is.EqualTo("crystal/gold/2"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.Gold, 5), levelsOnly, modId: null).CanonicalId, Is.EqualTo("crystal/gold"));
        }
    }

    private static readonly WorldResourceType[] ManaTypes =
    [
        WorldResourceType.RuneMana,
        WorldResourceType.DeathMana,
        WorldResourceType.InfernalMana,
        WorldResourceType.LifeMana,
        WorldResourceType.GroveMana
    ];

    private static IAssetMetadataProvider ManaPack()
    {
        TestMetadataProviderBuilder builder = new();

        foreach (WorldResourceType type in ManaTypes)
        {
            for (int level = 1; level <= 5; level++)
            {
                builder.WithAnimation(new AssetAnimationKey.Crystal(type, level) { ModId = null }, Metadata);
            }
        }

        return builder.Build();
    }

    [Test]
    public void ManaLevelKeyTest()
    {
        IAssetMetadataProvider assets = ManaPack();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 4, TurnsDone: 1, TotalTurns: 4, Paused: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.RuneMana, 1), assets, modId: null).CanonicalId, Is.EqualTo("crystal/rune-mana/1"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.GroveMana, 3), assets, modId: null).CanonicalId, Is.EqualTo("crystal/grove-mana/3"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.DeathMana, 5), assets, modId: null).CanonicalId, Is.EqualTo("crystal/death-mana/5"));

            // No upgrading sprite for mana sources: an upgrade keeps the current level's sprite.
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.LifeMana, 3, running), assets, modId: null).CanonicalId, Is.EqualTo("crystal/life-mana/3"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.InfernalMana, 3, running with { Paused = true }), assets, modId: null).CanonicalId, Is.EqualTo("crystal/infernal-mana/3"));
        }
    }

    [Test]
    public void ManaFallbackTest()
    {
        IAssetMetadataProvider empty = new TestMetadataProviderBuilder().Build();
        IAssetMetadataProvider someLevels = new TestMetadataProviderBuilder()
            .WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.RuneMana, 2) { ModId = null }, Metadata)
            .WithAnimation(new AssetAnimationKey.Crystal(WorldResourceType.Gold, 2) { ModId = null }, Metadata)
            .Build();

        using (Assert.EnterMultipleScope())
        {
            foreach (WorldResourceType type in ManaTypes)
            {
                Assert.That(ResourceNodeArt.GetAssetKey(Node(type, 4), empty, modId: null), Is.EqualTo(new AssetAnimationKey.Crystal(type) { ModId = null }));
            }

            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.RuneMana, 2), someLevels, modId: null).CanonicalId, Is.EqualTo("crystal/rune-mana/2"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.RuneMana, 3), someLevels, modId: null).CanonicalId, Is.EqualTo("crystal/rune-mana"));
            Assert.That(ResourceNodeArt.GetAssetKey(Node(WorldResourceType.DeathMana, 2), someLevels, modId: null).CanonicalId, Is.EqualTo("crystal/death-mana"));
        }
    }

    [Test]
    public void GrowthTest()
    {
        IAssetMetadataProvider assets = ManaPack();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 3, TurnsDone: 1, TotalTurns: 4, Paused: false);

        ResourceNodeArt.Growth? growth = ResourceNodeArt.GetGrowth(Node(WorldResourceType.RuneMana, 2, running), assets, modId: null);
        ResourceNodeArt.Growth? paused = ResourceNodeArt.GetGrowth(Node(WorldResourceType.RuneMana, 2, running with { TurnsDone = 3, Paused = true }), assets, modId: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(growth, Is.Not.Null);
            Assert.That(growth!.NextKey?.CanonicalId, Is.EqualTo("crystal/rune-mana/3"));
            Assert.That(growth.Progress, Is.EqualTo(0.25));
            Assert.That(growth.RingColor, Is.EqualTo(new SKColor(140, 210, 255)));

            // Paused upgrades still show the effect, at their progress.
            Assert.That(paused, Is.Not.Null);
            Assert.That(paused!.Progress, Is.EqualTo(0.75));

            Assert.That(ResourceNodeArt.GetGrowth(Node(WorldResourceType.DeathMana, 1, running with { TurnsDone = 0 }), assets, modId: null)!.Progress, Is.Zero);
            Assert.That(ResourceNodeArt.GetGrowth(Node(WorldResourceType.DeathMana, 1, running with { TurnsDone = 9 }), assets, modId: null)!.Progress, Is.EqualTo(1));
            Assert.That(ResourceNodeArt.GetGrowth(Node(WorldResourceType.DeathMana, 1, running with { TotalTurns = 0 }), assets, modId: null)!.Progress, Is.Zero);
        }
    }

    [Test]
    public void GrowthRingColourTest()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetRingColor(WorldResourceType.RuneMana), Is.EqualTo(new SKColor(140, 210, 255)));
            Assert.That(ResourceNodeArt.GetRingColor(WorldResourceType.DeathMana), Is.EqualTo(new SKColor(150, 230, 120)));
            Assert.That(ResourceNodeArt.GetRingColor(WorldResourceType.InfernalMana), Is.EqualTo(new SKColor(255, 110, 40)));
            Assert.That(ResourceNodeArt.GetRingColor(WorldResourceType.LifeMana), Is.EqualTo(new SKColor(255, 215, 90)));
            Assert.That(ResourceNodeArt.GetRingColor(WorldResourceType.GroveMana), Is.EqualTo(new SKColor(110, 230, 110)));
        }
    }

    [Test]
    public void GrowthWithoutLevelArtTest()
    {
        // Base pack only: the ring and sparkles still show the upgrade, there is just no ghost to draw.
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 2, TurnsDone: 1, TotalTurns: 2, Paused: false);
        ResourceNodeArt.Growth? growth = ResourceNodeArt.GetGrowth(Node(WorldResourceType.LifeMana, 1, running), new TestMetadataProviderBuilder().Build(), modId: null);

        Assert.That(growth, Is.Not.Null);
        Assert.That(growth!.NextKey, Is.Null);
        Assert.That(growth.Progress, Is.EqualTo(0.5));
    }

    [Test]
    public void NoGrowthTest()
    {
        IAssetMetadataProvider assets = ManaPack();
        WorldResourceNodeUpgrade running = new(new WorldPlayerId(1), TargetLevel: 3, TurnsDone: 1, TotalTurns: 4, Paused: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceNodeArt.GetGrowth(Node(WorldResourceType.GroveMana, 2), assets, modId: null), Is.Null);
            // Gold mines show their upgrading sprite instead.
            Assert.That(ResourceNodeArt.GetGrowth(Node(WorldResourceType.Gold, 2, running), assets, modId: null), Is.Null);
        }
    }

    [Test]
    public void GhostOpacityTest()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResourceGrowthRenderer.GetGhostOpacity(0, 1), Is.Zero);
            Assert.That(ResourceGrowthRenderer.GetGhostOpacity(0.5, 1), Is.EqualTo(0.5));
            Assert.That(ResourceGrowthRenderer.GetGhostOpacity(0.5, 0), Is.EqualTo(0.375));
            Assert.That(ResourceGrowthRenderer.GetGhostOpacity(1, 1), Is.EqualTo(1));
            Assert.That(ResourceGrowthRenderer.GetPulse(0, 35).Value, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(ResourceGrowthRenderer.GetPulse(35, 35).Loop, Is.EqualTo(1));
        }
    }
}
