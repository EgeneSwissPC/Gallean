using Avalonia;
using Gallean.Common;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;
using SkiaSharp;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client.Tests;

// The object lists and the object atlas ignore the fog; the renderer and the minimap hide fogged objects when drawing.
public sealed class WorldObjectFogTests
{
    private const int Side = 20;

    // Forests: variant 0 is a small red sprite packed into the object atlas, variant 1 a big lime one drawn directly.
    // The explored tiles are x 8..10, y 8..10: the trees at (9, 9) and (10, 8) are visible, the ones at (5, 3) and
    // (4, 17) have no explored tile within FogWindowMask.Padding tiles up and left of them. No big sprite covers
    // another tree's sample pixel.
    private static readonly WorldPosition VisibleSmallTree = new(9, 9);
    private static readonly WorldPosition VisibleBigTree = new(10, 8);
    private static readonly WorldPosition FoggedSmallTree = new(5, 3);
    private static readonly WorldPosition FoggedBigTree = new(4, 17);
    private static readonly WorldPosition RevealedTile = new(12, 12);

    private const int CanvasWidth = 2000;
    private const int CanvasHeight = 1400;
    private const float CanvasLeft = 700;
    private const float CanvasTop = 50;

    private static TestAssetProvider CreateAssets()
    {
        TestAssetProviderBuilder builder = new();
        Sprite groundSprite = builder.CreateSprite(SKColors.Transparent, 64, 32);
        Sprite smallTree = builder.CreateSprite(SKColors.Red, 4, 4);
        Sprite bigTree = builder.CreateSprite(SKColors.Lime, 600, 450);
        Sprite otherSprite = builder.CreateSprite(SKColors.Transparent, 1, 1);
        Animation animation = builder.CreateAnimation(
            new AssetAnimationMetadata(FrameCount: 1, Width: 1, Height: 1, OffsetX: 0, OffsetY: 0, TriggerFrame: null, SecondTriggerFrame: null),
            [builder.CreateSprite(SKColors.Transparent, 1, 1)]);

        return builder
            .ResolveSprite(key => key switch
            {
                AssetSpriteKey.Ground => groundSprite,
                AssetSpriteKey.Tree { Variant: 1 } => bigTree,
                AssetSpriteKey.Tree => smallTree,
                _ => otherSprite
            }, long.MaxValue)
            .ResolveAnimation(_ => animation, long.MaxValue)
            .ResolveSound(_ => null, long.MaxValue)
            .Build();
    }

    private static WorldState BuildState(bool withFoggedTrees, params WorldPosition[] extraExplored)
    {
        char[][] mapRows = [.. Enumerable.Range(0, Side).Select(_ => Enumerable.Repeat('.', Side).ToArray())];
        mapRows[VisibleSmallTree.Y][VisibleSmallTree.X] = '0';
        mapRows[VisibleBigTree.Y][VisibleBigTree.X] = '1';

        if (withFoggedTrees)
        {
            mapRows[FoggedSmallTree.Y][FoggedSmallTree.X] = '0';
            mapRows[FoggedBigTree.Y][FoggedBigTree.X] = '1';
        }

        char[][] fogRows = [.. Enumerable.Range(0, Side).Select(_ => Enumerable.Repeat('?', Side).ToArray())];

        for (int y = 8; y <= 10; y++)
        {
            for (int x = 8; x <= 10; x++)
            {
                fogRows[y][x] = '.';
            }
        }

        foreach (WorldPosition position in extraExplored)
        {
            fogRows[position.Y][position.X] = '.';
        }

        WorldMap map = TestHelpers.BuildMap(mapRows.Select(row => new string(row)));

        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Human, map) with
        {
            FogOfWar = TestHelpers.BuildFogOfWar(fogRows.Select(row => new string(row)))
        };

        return new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .Build()
            .State;
    }

    private static WorldRenderRequest MakeRequest(WorldState state, bool fogEnabled, bool objectHighlightEnabled = false)
    {
        return new WorldRenderRequest(
            state,
            new WorldPlayerId(1),
            Cursor: WorldCursor.Empty,
            FogEnabled: fogEnabled,
            Animation: null,
            IsPlayingEvent: false,
            ReachHighlightEnabled: false,
            MapGridEnabled: false,
            ObjectHighlightEnabled: objectHighlightEnabled);
    }

    private static WorldRenderComposer CreateComposer()
    {
        return new WorldRenderComposer(new TestGameDefinitionProviderBuilder().Build(), GameScenarioProvider.Empty, new TestMetadataProviderBuilder().Build());
    }

    private static WorldRenderState Compose(WorldState state, bool fogEnabled)
    {
        return CreateComposer().Compose(MakeRequest(state, fogEnabled));
    }

    // The world view without the fog layer, so only the draw-time object filter can hide an object.
    private static SKBitmap RenderObjects(WorldRenderState state, TestAssetProvider assets)
    {
        WorldRenderState withoutFogLayer = state with { FogTiles = [] };
        WorldRenderContent content = new WorldRenderContentProvider().Get(withoutFogLayer, assets);
        SKBitmap bitmap = new(new SKImageInfo(CanvasWidth, CanvasHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        using SKCanvas canvas = new(bitmap);

        canvas.Clear(SKColors.Transparent);
        canvas.Translate(CanvasLeft, CanvasTop);
        new WorldRenderer().Render(canvas, content, withoutFogLayer, assets, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, renderResolution: 1.0f, hitboxOverlay: false);
        canvas.Flush();

        return bitmap;
    }

    private static SKColor GetTreeColor(SKBitmap bitmap, WorldPosition tree)
    {
        // Tree sprites have no offset: their top-left corner is the tile centre.
        Point center = WorldTransform.ToWorldPoint(tree);

        return bitmap.GetPixel((int)(center.X + CanvasLeft) + 2, (int)(center.Y + CanvasTop) + 2);
    }

    private static int CountDifferences(SKBitmap first, SKBitmap second)
    {
        int count = 0;

        for (int y = 0; y < first.Height; y++)
        {
            for (int x = 0; x < first.Width; x++)
            {
                if (first.GetPixel(x, y) != second.GetPixel(x, y))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static int CountDifferences(SKImage first, SKImage second)
    {
        using SKBitmap firstBitmap = SKBitmap.FromImage(first);
        using SKBitmap secondBitmap = SKBitmap.FromImage(second);

        Assert.That((secondBitmap.Width, secondBitmap.Height), Is.EqualTo((firstBitmap.Width, firstBitmap.Height)));

        return CountDifferences(firstBitmap, secondBitmap);
    }

    [Test]
    public void ObjectListsIgnoreFogTest()
    {
        WorldRenderState renderState = Compose(BuildState(withFoggedTrees: true), fogEnabled: true);

        Assert.That(renderState.MapObjects.Select(item => item.Position), Is.EquivalentTo(new[] { VisibleSmallTree, VisibleBigTree, FoggedSmallTree, FoggedBigTree }));
        Assert.That(renderState.MapObjects.Where(renderState.ObjectFog.IsVisible).Select(item => item.Position), Is.EquivalentTo(new[] { VisibleSmallTree, VisibleBigTree }));
    }

    [Test]
    public void RevealKeepsObjectAtlasTest()
    {
        using TestAssetProvider assets = CreateAssets();
        WorldRenderComposer composer = CreateComposer();
        WorldRenderContentProvider provider = new();

        WorldRenderState first = composer.Compose(MakeRequest(BuildState(withFoggedTrees: true), fogEnabled: true));
        WorldRenderContent firstContent = provider.Get(first, assets);
        WorldRenderState second = composer.Compose(MakeRequest(BuildState(withFoggedTrees: true, RevealedTile), fogEnabled: true));
        WorldRenderContent secondContent = provider.Get(second, assets);

        Assert.That(second.FogTiles, Is.Not.SameAs(first.FogTiles));
        Assert.That(second.ObjectFog, Is.Not.SameAs(first.ObjectFog));
        Assert.That(second.MapObjects, Is.SameAs(first.MapObjects));
        Assert.That(secondContent.ObjectAtlas, Is.SameAs(firstContent.ObjectAtlas));
        Assert.That(secondContent.ObjectSpriteDepths, Is.SameAs(firstContent.ObjectSpriteDepths));
        Assert.That(secondContent.ObjectSpriteFootprints, Is.SameAs(firstContent.ObjectSpriteFootprints));
        // Merged with the stacks' city shields, which the composer still filters by the fog: same sprites, new list.
        Assert.That(secondContent.DirectSprites, Is.EqualTo(firstContent.DirectSprites));
        Assert.That(secondContent.MountainClouds, Is.SameAs(firstContent.MountainClouds));
        Assert.That(secondContent.ObjectFog, Is.SameAs(second.ObjectFog));
    }

    [Test]
    public void FoggedObjectsAreNotDrawnTest()
    {
        using TestAssetProvider assets = CreateAssets();

        WorldRenderState fogged = Compose(BuildState(withFoggedTrees: true), fogEnabled: true);
        WorldRenderState withoutFoggedTrees = Compose(BuildState(withFoggedTrees: false), fogEnabled: true);

        using SKBitmap foggedImage = RenderObjects(fogged, assets);
        using SKBitmap expectedImage = RenderObjects(withoutFoggedTrees, assets);
        using SKBitmap unfilteredImage = RenderObjects(fogged with { ObjectFog = WorldObjectFog.AllVisible }, assets);

        // One packed (atlas) and one direct sprite of each kind are fogged.
        Assert.That(fogged.MapObjects.Where(item => !fogged.ObjectFog.IsVisible(item)).Select(item => item.Position), Is.EquivalentTo(new[] { FoggedSmallTree, FoggedBigTree }));
        Assert.That(GetTreeColor(foggedImage, VisibleSmallTree), Is.EqualTo(SKColors.Red));
        Assert.That(GetTreeColor(foggedImage, VisibleBigTree), Is.EqualTo(SKColors.Lime));
        Assert.That(GetTreeColor(unfilteredImage, FoggedSmallTree), Is.EqualTo(SKColors.Red));
        Assert.That(GetTreeColor(unfilteredImage, FoggedBigTree), Is.EqualTo(SKColors.Lime));
        Assert.That(GetTreeColor(foggedImage, FoggedSmallTree), Is.Not.EqualTo(SKColors.Red));
        Assert.That(GetTreeColor(foggedImage, FoggedBigTree), Is.Not.EqualTo(SKColors.Lime));
        Assert.That(CountDifferences(foggedImage, expectedImage), Is.Zero);
    }

    [Test]
    public void FogDisabledDrawsEveryObjectTest()
    {
        using TestAssetProvider assets = CreateAssets();

        WorldRenderState renderState = Compose(BuildState(withFoggedTrees: true), fogEnabled: false);

        using SKBitmap image = RenderObjects(renderState, assets);

        Assert.That(renderState.ObjectFog.IsAllVisible, Is.True);
        Assert.That(renderState.MapObjects.All(renderState.ObjectFog.IsVisible), Is.True);
        Assert.That(GetTreeColor(image, VisibleSmallTree), Is.EqualTo(SKColors.Red));
        Assert.That(GetTreeColor(image, FoggedSmallTree), Is.EqualTo(SKColors.Red));
        Assert.That(GetTreeColor(image, FoggedBigTree), Is.EqualTo(SKColors.Lime));
    }

    [Test]
    public void FoggedObjectsAreNotOnMinimapTest()
    {
        using TestAssetProvider assets = CreateAssets();

        WorldRenderState fogged = Compose(BuildState(withFoggedTrees: true), fogEnabled: true);
        WorldRenderState withoutFoggedTrees = Compose(BuildState(withFoggedTrees: false), fogEnabled: true);
        WorldRenderState unfogged = Compose(BuildState(withFoggedTrees: true), fogEnabled: false);
        WorldRenderState unfoggedWithoutFoggedTrees = Compose(BuildState(withFoggedTrees: false), fogEnabled: false);

        SKImage foggedMinimap = new WorldRenderContentProvider().Get(fogged, assets).MinimapImage;
        SKImage expectedMinimap = new WorldRenderContentProvider().Get(withoutFoggedTrees, assets).MinimapImage;
        SKImage unfoggedMinimap = new WorldRenderContentProvider().Get(unfogged, assets).MinimapImage;
        SKImage unfoggedExpectedMinimap = new WorldRenderContentProvider().Get(unfoggedWithoutFoggedTrees, assets).MinimapImage;

        Assert.That(CountDifferences(foggedMinimap, expectedMinimap), Is.Zero);
        // Without fog the same trees do show on the minimap.
        Assert.That(CountDifferences(unfoggedMinimap, unfoggedExpectedMinimap), Is.Positive);
    }

    [Test]
    public void MinimapRevealMatchesFreshBuildTest()
    {
        using TestAssetProvider assets = CreateAssets();

        // (3, 16) is in the fog window of the big tree at (4, 17): revealing it shows the tree. Without the hidden tiles
        // the minimap image is the object image the provider updates in place.
        // One composer and one provider, as in the game: the reveal keeps the object atlas and updates the image.
        WorldRenderComposer composer = CreateComposer();
        WorldRenderState before = WithoutHiddenTiles(composer.Compose(MakeRequest(BuildState(withFoggedTrees: true), fogEnabled: true)));
        WorldRenderState after = WithoutHiddenTiles(composer.Compose(MakeRequest(BuildState(withFoggedTrees: true, new WorldPosition(3, 16)), fogEnabled: true)));
        WorldRenderContentProvider provider = new();

        WorldRenderContent beforeContent = provider.Get(before, assets);
        WorldRenderContent updatedContent = provider.Get(after, assets);
        SKImage beforeMinimap = beforeContent.MinimapImage;
        SKImage updatedMinimap = updatedContent.MinimapImage;
        SKImage freshMinimap = new WorldRenderContentProvider().Get(after, assets).MinimapImage;

        Assert.That(updatedContent.ObjectAtlas, Is.SameAs(beforeContent.ObjectAtlas));
        Assert.That(after.ObjectFog.IsVisible(new WorldFootprint(FoggedBigTree, 1, 1)), Is.True);
        Assert.That(CountDifferences(beforeMinimap, freshMinimap), Is.Positive);
        Assert.That(CountDifferences(updatedMinimap, freshMinimap), Is.Zero);

        static WorldRenderState WithoutHiddenTiles(WorldRenderState state)
        {
            return state with { Minimap = state.Minimap with { HiddenPositions = [] } };
        }
    }

    [Test]
    public void MountainCloudsCarryFootprintTest()
    {
        using TestAssetProvider assets = CreateAssets();
        WorldRenderState state = Compose(BuildState(withFoggedTrees: false), fogEnabled: true);
        WorldFootprint footprint = new(new WorldPosition(12, 2), 5, 5);
        AssetSpriteKey.Mountain key = new(WorldRace.Neutral, 5, 0) { ModId = null };

        WorldRenderState withCloud = state with
        {
            MapObjects = [new MountainCloud(footprint.TopLeft, 0, footprint, key, 0.0, MountainCloudLayer.Back)]
        };

        WorldRenderContent content = new WorldRenderContentProvider().Get(withCloud, assets);

        Assert.That(content.MountainClouds.Select(cloud => cloud.FogFootprint), Is.EqualTo(new WorldFootprint?[] { footprint }));
        Assert.That(withCloud.ObjectFog.IsVisible(footprint), Is.False);
    }

    // Upstream's Alt object highlight runs over the object lists, which keep fogged objects here: it must skip them.
    [Test]
    public void ObjectHighlightSkipsFoggedObjectsTest()
    {
        WorldState state = BuildState(withFoggedTrees: false);
        WorldPosition visibleBag = new(9, 10);
        WorldPosition foggedBag = new(3, 4);
        state = state with
        {
            Bags = state.Bags
                .Add(new WorldBagId("BagVisible"), new WorldBag(new WorldBagId("BagVisible"), visibleBag, new WorldObjectVariant(0), WorldInventory.Empty, AiPriority: 0))
                .Add(new WorldBagId("BagFogged"), new WorldBag(new WorldBagId("BagFogged"), foggedBag, new WorldObjectVariant(0), WorldInventory.Empty, AiPriority: 0))
        };

        WorldRenderState fogged = CreateComposer().Compose(MakeRequest(state, fogEnabled: true, objectHighlightEnabled: true));
        WorldRenderState unfogged = CreateComposer().Compose(MakeRequest(state, fogEnabled: false, objectHighlightEnabled: true));

        Assert.That(fogged.Highlights.Items.Select(highlight => highlight.Target.Position), Is.EqualTo(new[] { visibleBag }));
        Assert.That(unfogged.Highlights.Items.Select(highlight => highlight.Target.Position), Is.EquivalentTo(new[] { visibleBag, foggedBag }));
    }
}
