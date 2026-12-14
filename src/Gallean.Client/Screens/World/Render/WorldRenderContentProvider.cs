using Avalonia;
using Avalonia.Skia;
using Gallean.Common;
using SkiaSharp;
using static Gallean.Client.WorldRenderContent;
using static Gallean.Client.WorldRenderLayout;
using static Gallean.Client.WorldRenderState;

namespace Gallean.Client;

internal sealed partial class WorldRenderContentProvider
{
    private sealed record MinimapContent(SKImage ObjectsImage, MinimapState Minimap);

    private sealed record ObjectLayer(SpriteAtlas Atlas, int[] SpriteDepths, WorldFootprint[] SpriteFootprints, IReadOnlyList<DirectSprite> DirectSprites);

    private sealed record FogContent(FogLayer? Layer);

    private sealed record TerrainExpansionContent(TerrainExpansionLayer? Layer);

    private sealed record WaterContent(WaterLayer? Layer);

    private sealed record StackLayer(IReadOnlyList<StackSprite> Stacks, IReadOnlyList<DirectSprite> DirectSprites);

    private sealed record DirectSpriteContent(IReadOnlyList<DirectSprite> ObjectSprites, IReadOnlyList<DirectSprite> ShieldSprites);

    private closed record ObjectSprite
    {
        public sealed record Packed(SpriteAtlasSource.AbstractSprite Sprite) : ObjectSprite;

        public sealed record Direct(DirectSprite Sprite) : ObjectSprite;
    }

    private readonly record struct EdgeOverlayPixel(int Index, int[] Neighbors);

    private readonly record struct LandOverlayKey(AssetSpriteKey Mask, WorldMapTerrain Terrain, SKPointI Phase);

    private readonly record struct TerrainTexture(SKImage Image, int Scale);

    private const double MinimapNativeHalfWidth = 3;
    private const int DefaultFogChunkTiles = 128;

    // The minimap image is shown in a box about 205 px wide (times the UI scale). At 3 px per half tile a 1024x1024 map
    // made a 6150x3075 image (75 MB, redrawn on every step that reveals fog). Above this width the tiles get smaller
    // instead; maps up to 168 tiles across (every original quest) keep their exact image.
    private const double MinimapMaxNativeWidth = 1024;
    private const double MinimapTileOverlap = 1;
    private const float MinimapBlurStrength = 0.6f;
    private const double MinimapCullMargin = 512;
    private const int TerrainTileBleed = 1;
    private const int MaxPackedObjectPixels = 512 * 512;

    private readonly Part<MapTerrain, SpriteAtlas> borderAtlasPart = new();
    private readonly TexturePart borderAtlasTexturePart = new();
    private readonly Part<MapTerrain, SpriteAtlas> coastAtlasPart = new();
    private readonly TexturePart coastAtlasTexturePart = new();
    private readonly Part<DirectSpriteContent, DirectSpriteContent, IReadOnlyList<DirectSprite>> directSpritesPart = new(static content => content);
    private readonly Fog fogBuilder;
    private readonly Part<IReadOnlyList<FogTile>, FogContent> fogPart = new();
    private readonly Part<MapTerrain, IReadOnlyList<GroundLayer>> groundLayersPart = new();
    private readonly Part<IReadOnlyList<MapObject>, IReadOnlyList<HitTarget>> hitTargetsPart = new();
    private readonly OverlayPart<IReadOnlyList<MapTileBorder>, LandOverlayKey> landOverlayPart = new();
    private readonly Part<MapTerrain, SKPath> mapClipPart = new();
    // The image holds the terrain, the objects and the hidden tiles; the markers are drawn on top by MinimapRenderer.
    // Keying on the hidden tiles list instead of the whole MinimapState keeps a moving stack from rebuilding it.
    private readonly Part<MinimapContent, (SKImage, int, int, IReadOnlyList<WorldPosition>), SKImage> minimapImagePart =
        new(static content => (content.ObjectsImage, content.Minimap.MapWidth, content.Minimap.MapHeight, content.Minimap.HiddenPositions));
    private readonly MinimapObjects minimapObjects = new(GetMinimapLayout);
    private WorldRenderState? lastBuiltState;
    private readonly Part<MapTerrain, SKImage> minimapTerrainPart = new();
    private readonly OverlayPart<IReadOnlyList<MapObject>, AssetSpriteKey> mountainCloudMaskPart = new();
    private readonly Part<IReadOnlyList<MapObject>, IReadOnlyList<MountainCloudSprite>> mountainCloudsPart = new();
    private readonly Part<IReadOnlyList<MapObject>, ObjectLayer> objectAtlasPart = new();
    private readonly TexturePart objectAtlasTexturePart = new();
    private readonly Part<WorldRenderState, HighlightOverlay, IReadOnlyList<HighlightLayer>> highlightsPart = new(static state => state.Highlights);
    private readonly Part<WorldRenderState, MapGridOverlay?, MapGridContent> mapGridPart = new(static state => state.MapGrid);
    private readonly Part<WorldRenderState, ReachOverlay?, ReachContent> reachPart = new(static state => state.Reach);
    private readonly Part<MapTerrain, SpriteAtlas> roadAtlasPart = new();
    private readonly TexturePart roadAtlasTexturePart = new();
    private readonly Part<IReadOnlyList<MapObject>, StackLayer> stackLayerPart = new();
    private readonly OverlayPart<IReadOnlyList<MapTileBorder>, LandOverlayKey> terrainExpansionLandOverlayPart = new();
    private readonly Part<WorldRenderState, TerrainExpansionAnimation?, TerrainExpansionContent> terrainExpansionPart = new(static state => state.TerrainExpansion);
    private readonly Part<WorldRenderState, (MapTerrain Terrain, TerrainExpansionAnimation? TerrainExpansion), Terrains> terrainsPart = new(static state => (state.Terrain, state.TerrainExpansion));
    private readonly Part<Terrains, Terrains, IReadOnlyDictionary<WorldMapTerrain, TerrainTexture>> terrainTexturesPart = new(static terrains => terrains);
    private readonly Part<WaterTiles, WaterTiles, WaterContent> waterPart = new(static tiles => tiles);
    private readonly Part<MapTerrain, WaterTiles> waterTilesPart = new();
    private readonly SKShader mapGridMask = MapGrid.BuildMask();
    private readonly MapGrid mapGridBuilder = new();
    private readonly WorldReachShaderProgram reachShaderProgram = Reach.BuildProgram();
    private readonly WorldHighlightShaderProgram highlightShaderProgram = new();
    private readonly WorldMountainCloudShaderProgram mountainCloudShaderProgram = MountainClouds.BuildProgram();
    private readonly WorldBattleTransitionShaderProgram battleTransitionShaderProgram = new();
    private readonly Lock buildLock = new();
    private readonly AtlasTextureTracker textureTracker = new();

    public WorldRenderContentProvider()
        : this(DefaultFogChunkTiles)
    {
    }

    // Tests pass a small chunk size so a few-tile map crosses chunk seams.
    internal WorldRenderContentProvider(int fogChunkTiles)
    {
        fogBuilder = new Fog(fogChunkTiles);
    }

    // Tests check which grid chunks a map change rebuilt.
    internal MapGrid MapGridBuilder => mapGridBuilder;

    public WorldRenderContent Get(WorldRenderState state, IAssetProvider assets)
    {
        lock (buildLock)
        {
            return Build(state, assets);
        }
    }

    // Disposes the atlas textures that are neither cached by this provider (unless the caches are being released)
    // nor referenced by a content that can still be drawn. The drawable contents are queried while the build lock is
    // held, so no build can replace a cached texture in between. Skipped while a build is running; the caller retries
    // after the build.
    public bool TryReleaseUnusedTextures(Func<(IReadOnlyList<WorldRenderContent> DrawableContents, bool KeepCached)> getDrawableContents)
    {
        if (!buildLock.TryEnter())
        {
            return false;
        }

        try
        {
            (IReadOnlyList<WorldRenderContent> drawableContents, bool keepCached) = getDrawableContents();
            List<AtlasTexture> used = [];

            foreach (WorldRenderContent content in drawableContents)
            {
                AddTextures(used, content.CoastAtlas, content.BorderAtlas, content.RoadAtlas, content.ObjectAtlas);
                AddTextures(used, content.TerrainExpansion?.CoastAtlas, content.TerrainExpansion?.BorderAtlas);
            }

            if (keepCached)
            {
                AddTextures(used, coastAtlasPart.CachedValue, borderAtlasPart.CachedValue, roadAtlasPart.CachedValue, objectAtlasPart.CachedValue?.Atlas);
                AddTextures(used, terrainExpansionPart.CachedValue?.Layer?.CoastAtlas, terrainExpansionPart.CachedValue?.Layer?.BorderAtlas);

                foreach (TexturePart part in (ReadOnlySpan<TexturePart>)[borderAtlasTexturePart, coastAtlasTexturePart, objectAtlasTexturePart, roadAtlasTexturePart])
                {
                    if (part.CachedTexture is { } texture)
                    {
                        used.Add(texture);
                    }
                }
            }

            textureTracker.ReleaseUnused(used);

            return true;
        }
        finally
        {
            buildLock.Exit();
        }
    }

    private static void AddTextures(List<AtlasTexture> textures, params ReadOnlySpan<SpriteAtlas?> atlases)
    {
        foreach (SpriteAtlas? atlas in atlases)
        {
            if (atlas is not null)
            {
                textures.Add(atlas.Texture);
            }
        }
    }

    private WorldRenderContent Build(WorldRenderState state, IAssetProvider assets)
    {
        Terrains terrains = terrainsPart.Resolve(state, Terrains.Build);
        IReadOnlyDictionary<WorldMapTerrain, TerrainTexture> terrainTextures = terrainTexturesPart.Resolve(terrains, source => BuildTerrainTextures(source, assets));
        IReadOnlyList<GroundLayer> groundLayers = groundLayersPart.Resolve(state.Terrain, terrain => BuildGroundLayers(terrain, terrainTextures));
        WaterTiles waterTiles = waterTilesPart.Resolve(state.Terrain, WaterTiles.Build);
        WaterContent water = waterPart.Resolve(waterTiles, tiles => new WaterContent(Water.Build(tiles, assets)));
        SpriteAtlas coastAtlas = coastAtlasPart.Resolve(state.Terrain, terrain => BuildCoastAtlas(terrain, assets));
        SpriteAtlas borderAtlas = borderAtlasPart.Resolve(state.Terrain, terrain => BuildBorderAtlas(terrain, terrainTextures, assets, landOverlayPart));
        SpriteAtlas roadAtlas = roadAtlasPart.Resolve(state.Terrain, terrain => BuildRoadAtlas(terrain, assets));
        TerrainExpansionContent terrainExpansion = terrainExpansionPart.Resolve(state, source => new TerrainExpansionContent(BuildTerrainExpansion(source.TerrainExpansion, terrainTextures, assets)));
        ObjectLayer objectLayer = objectAtlasPart.Resolve(state.MapObjects, objects => BuildObjectAtlas(objects, assets));
        IReadOnlyList<MountainCloudSprite> mountainClouds = mountainCloudsPart.Resolve(state.MapObjects, objects => BuildMountainClouds(objects, assets));
        StackLayer stackLayer = stackLayerPart.Resolve(state.Stacks, objects => BuildStackLayer(objects, assets));
        IReadOnlyList<DirectSprite> directSprites = directSpritesPart.Resolve(new DirectSpriteContent(objectLayer.DirectSprites, stackLayer.DirectSprites), MergeDirectSprites);
        FogContent fog = fogPart.Resolve(state.FogTiles, fogTiles => fogBuilder.Build(fogTiles, state.Terrain.Map));
        MapGridContent mapGrid = mapGridPart.Resolve(state, source => mapGridBuilder.Build(source.MapGrid, mapGridMask));
        ReachContent reach = reachPart.Resolve(state, source => Reach.Build(source.Reach));
        IReadOnlyList<HighlightLayer> highlights = highlightsPart.Resolve(state, source => Highlights.Build(source.Highlights, assets));
        SKPath mapClip = mapClipPart.Resolve(state.Terrain, terrain => BuildMapClip(terrain.Map));
        SKImage minimapTerrainImage = minimapTerrainPart.Resolve(state.Terrain, terrain => BuildMinimapTerrainImage(terrain, groundLayers, water.Layer, coastAtlas, borderAtlas, roadAtlas, GetMinimapLayout(terrain.Map.Width, terrain.Map.Height)));
        SKImage minimapObjectsImage = minimapObjects.Resolve(minimapTerrainImage, objectLayer, state.ObjectFog, state.Minimap.MapWidth, state.Minimap.MapHeight, assets);
        SKImage minimapImage = minimapImagePart.Resolve(new MinimapContent(minimapObjectsImage, state.Minimap), content => BuildMinimapImage(content, GetMinimapLayout(content.Minimap.MapWidth, content.Minimap.MapHeight)));
        lastBuiltState = state;
        IReadOnlyList<HitTarget> hitTargets = hitTargetsPart.Resolve(state.Stacks, objects => BuildHitTargets(objects, assets));

        return new WorldRenderContent(
            groundLayers,
            water.Layer,
            coastAtlas,
            borderAtlas,
            roadAtlas,
            terrainExpansion.Layer,
            objectLayer.Atlas,
            objectLayer.SpriteDepths,
            directSprites,
            mountainClouds,
            stackLayer.Stacks,
            fog.Layer,
            mapGrid.Layers,
            reach.Layer,
            highlights,
            mapClip,
            minimapImage,
            hitTargets,
            reachShaderProgram,
            highlightShaderProgram,
            mountainCloudShaderProgram,
            battleTransitionShaderProgram)
        {
            ObjectFog = state.ObjectFog,
            ObjectSpriteFootprints = objectLayer.SpriteFootprints
        };
    }

    private static Dictionary<WorldMapTerrain, TerrainTexture> BuildTerrainTextures(Terrains terrains, IAssetProvider assets)
    {
        using CleanupList leases = new();

        Dictionary<WorldMapTerrain, TerrainTexture> textures = [];

        foreach (WorldMapTerrain terrain in terrains.Values)
        {
            textures[terrain] = BuildTerrainTexture(terrains.ModId, terrain, assets, leases);
        }

        return textures;
    }

    private static List<GroundLayer> BuildGroundLayers(MapTerrain terrain, IReadOnlyDictionary<WorldMapTerrain, TerrainTexture> terrainTextures)
    {
        Dictionary<WorldMapTerrain, List<WorldPosition>> regions = [];

        foreach (MapTile tile in terrain.MapTiles)
        {
            if (tile.Surface is MapTileSurface.Ground ground)
            {
                if (!regions.TryGetValue(ground.Terrain, out List<WorldPosition>? tiles))
                {
                    tiles = [];
                    regions[ground.Terrain] = tiles;
                }

                tiles.Add(tile.Position);
            }
        }

        List<GroundLayer> layers = [];

        foreach (WorldMapTerrain groundTerrain in terrain.GroundTerrains)
        {
            List<WorldPosition> tiles = regions[groundTerrain];
            TerrainTexture texture = terrainTextures[groundTerrain];
            SKMatrix transform = SKMatrix.CreateScale(1.0f / texture.Scale, 1.0f / texture.Scale);

            SKShader terrainShader = texture.Image.ToShader(
                SKShaderTileMode.Repeat,
                SKShaderTileMode.Repeat,
                RenderSamplingOptions.Linear,
                transform);

            layers.Add(new GroundLayer(BuildTileMeshChunks(tiles, TerrainTileBleed), terrainShader));
        }

        return layers;
    }

    private static SKVertices BuildTileMesh(IReadOnlyList<WorldPosition> tiles, int bleed)
    {
        (List<SKPoint> positions, List<(int Top, int Right, int Bottom, int Left)> tileCorners) = BuildTileCorners(tiles, bleed);
        List<int> indexes = new(tiles.Count * 6);

        foreach ((int top, int right, int bottom, int left) in tileCorners)
        {
            indexes.AddRange([top, right, bottom, top, bottom, left]);
        }

        return TileMeshVertices.Create(positions, indexes);
    }

    private static TileMeshChunks BuildTileMeshChunks(IReadOnlyList<WorldPosition> tiles, int bleed)
    {
        (List<SKPoint> positions, List<(int Top, int Right, int Bottom, int Left)> tileCorners) = BuildTileCorners(tiles, bleed);

        return TileMeshChunks.Create(tiles, tileCorners, positions);
    }

    private static (List<SKPoint> Positions, List<(int Top, int Right, int Bottom, int Left)> TileCorners) BuildTileCorners(
        IReadOnlyList<WorldPosition> tiles,
        int bleed)
    {
        Dictionary<(int X, int Y), int> corners = [];
        List<SKPoint> positions = [];
        List<(int Top, int Right, int Bottom, int Left)> tileCorners = new(tiles.Count);

        foreach (WorldPosition tile in tiles)
        {
            int top = Corner(tile.X, tile.Y);
            int right = Corner(tile.X + 1, tile.Y);
            int bottom = Corner(tile.X + 1, tile.Y + 1);
            int left = Corner(tile.X, tile.Y + 1);

            positions[top] += new SKPoint(0, -bleed / 2.0f);
            positions[right] += new SKPoint(bleed, 0);
            positions[bottom] += new SKPoint(0, bleed / 2.0f);
            positions[left] += new SKPoint(-bleed, 0);

            tileCorners.Add((top, right, bottom, left));
        }

        return (positions, tileCorners);

        int Corner(int x, int y)
        {
            if (!corners.TryGetValue((x, y), out int index))
            {
                Point point = WorldTransform.ToWorldPoint(x - 0.5, y - 0.5);
                index = positions.Count;
                positions.Add(point.ToSKPoint());
                corners[(x, y)] = index;
            }

            return index;
        }
    }

    private static TerrainTexture BuildTerrainTexture(ModId? modId, WorldMapTerrain terrain, IAssetProvider assets, CleanupList leases)
    {
        Sprite ground = leases.Add(assets.GetRequiredSprite(new AssetSpriteKey.Ground(terrain) { ModId = modId })).Value;
        int scale = ground.Metadata.PixelScale;

        SKImageInfo info = new(ground.Metadata.PixelWidth, ground.Metadata.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(ground.Image, 0, 0, RenderSamplingOptions.Nearest);

        SKImage image = surface.CreateRasterImage();

        return new TerrainTexture(image, scale);
    }

    private static SKPointI GetTerrainPhase(WorldPosition position, TerrainTexture texture)
    {
        Point center = WorldTransform.ToWorldPoint(position);
        int left = (int)center.X - WorldTransform.TileHalfWidth;
        int top = (int)center.Y - WorldTransform.TileHalfHeight;

        return new SKPointI(left.Mod(texture.Image.Width / texture.Scale), top.Mod(texture.Image.Height / texture.Scale));
    }

    private SpriteAtlas BuildBorderAtlas(
        MapTerrain terrain,
        IReadOnlyDictionary<WorldMapTerrain, TerrainTexture> terrainTextures,
        IAssetProvider assets,
        OverlayPart<IReadOnlyList<MapTileBorder>, LandOverlayKey> landOverlays)
    {
        using CleanupList leases = new();

        List<SpriteAtlasSource.AbstractSprite> sprites = [.. GetBorderSprites(terrain.Borders, terrainTextures, assets, leases, landOverlays)];
        SpriteAtlasSource.Plan plan = SpriteAtlasSource.CreatePlan(sprites);
        AtlasTexture texture = textureTracker.Add(borderAtlasTexturePart.Resolve(plan.Regions, AtlasTexture.Build));

        return SpriteAtlasSource.FromPlan(plan, texture).CreateAtlas();
    }

    private IEnumerable<SpriteAtlasSource.AbstractSprite> GetBorderSprites(
        IReadOnlyList<MapTileBorder> borders,
        IReadOnlyDictionary<WorldMapTerrain, TerrainTexture> terrainTextures,
        IAssetProvider assets,
        CleanupList leases,
        OverlayPart<IReadOnlyList<MapTileBorder>, LandOverlayKey> landOverlays)
    {
        Dictionary<AssetSpriteKey, SKImage> maskImages = [];
        Dictionary<int, EdgeOverlayPixel[]> edgePixels = [];

        foreach (MapTileBorder border in borders)
        {
            TerrainTexture terrainTexture = terrainTextures[border.GroundTerrain];
            SKPointI phase = GetTerrainPhase(border.Position, terrainTexture);

            SKImage overlayImage = landOverlays.Resolve(
                borders,
                new LandOverlayKey(border.MaskKey, border.GroundTerrain, phase),
                () => RenderLandOverlay(terrainTexture, phase, GetMaskImage(border.MaskKey), GetEdgePixels(terrainTexture.Scale)));

            Point center = WorldTransform.ToWorldPoint(border.Position);

            yield return new SpriteAtlasSource.StaticSprite(
                new AtlasTexture.RegionKey(overlayImage, overlayImage.Width, overlayImage.Height),
                center.X - WorldTransform.TileHalfWidth,
                center.Y - WorldTransform.TileHalfHeight,
                WorldTransform.TileWidth);
        }

        yield break;

        SKImage GetMaskImage(AssetSpriteKey key)
        {
            if (!maskImages.TryGetValue(key, out SKImage? image))
            {
                image = leases.Add(assets.GetRequiredSprite(key)).Value.Image;
                maskImages[key] = image;
            }

            return image;
        }

        EdgeOverlayPixel[] GetEdgePixels(int scale)
        {
            if (!edgePixels.TryGetValue(scale, out EdgeOverlayPixel[]? pixels))
            {
                pixels = CreateEdgeOverlayPixels(WorldTransform.TileWidth * scale, WorldTransform.TileHeight * scale);
                edgePixels[scale] = pixels;
            }

            return pixels;
        }
    }

    private static SKImage RenderLandOverlay(TerrainTexture terrainTexture, SKPointI phase, SKImage mask, EdgeOverlayPixel[] edgePixels)
    {
        int scale = terrainTexture.Scale;
        SKImageInfo info = new(WorldTransform.TileWidth * scale, WorldTransform.TileHeight * scale, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);

        SKMatrix terrainTransform = SKMatrix.CreateScaleTranslation(1.0f / scale, 1.0f / scale, -phase.X, -phase.Y);
        SKMatrix maskTransform = SKMatrix.CreateScale((float)WorldTransform.TileWidth / mask.Width, (float)WorldTransform.TileHeight / mask.Height);

        using SKShader terrainShader = terrainTexture.Image.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, RenderSamplingOptions.Nearest, terrainTransform);
        using SKShader maskShader = mask.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, RenderSamplingOptions.Linear, maskTransform);
        using SKPaint terrainPaint = new() { IsAntialias = false, Shader = terrainShader };
        using SKPaint maskPaint = new() { BlendMode = SKBlendMode.DstIn, Shader = maskShader };
        using SKVertices tile = MakeTerrainTileMesh();

        canvas.DrawVertices(tile, SKBlendMode.Modulate, terrainPaint);
        canvas.DrawRect(new SKRect(0, 0, WorldTransform.TileWidth, WorldTransform.TileHeight), maskPaint);

        using SKPixmap pixels = surface.PeekPixels();

        return AdjustEdgeOverlay(info, pixels.GetPixelSpan(), edgePixels);
    }

    private static SKImage AdjustEdgeOverlay(SKImageInfo info, ReadOnlySpan<byte> source, EdgeOverlayPixel[] edgePixels)
    {
        const int alphaChannel = 3;

        byte[] target = [.. source];

        foreach (EdgeOverlayPixel pixel in edgePixels)
        {
            int bestIndex = pixel.Index;

            foreach (int neighbor in pixel.Neighbors)
            {
                if (source[neighbor + alphaChannel] > source[bestIndex + alphaChannel])
                {
                    bestIndex = neighbor;
                }
            }

            source.Slice(bestIndex, 4).CopyTo(target.AsSpan(pixel.Index, 4));
        }

        return SKImage.FromPixelCopy(info, target);
    }

    private static EdgeOverlayPixel[] CreateEdgeOverlayPixels(int width, int height)
    {
        List<EdgeOverlayPixel> pixels = [];

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!IsInsideTile(x, y, width, height))
                {
                    List<int> neighbors = [];
                    bool touchesTile = false;

                    for (int neighborY = Math.Max(0, y - 1); neighborY <= Math.Min(height - 1, y + 1); neighborY++)
                    {
                        for (int neighborX = Math.Max(0, x - 1); neighborX <= Math.Min(width - 1, x + 1); neighborX++)
                        {
                            neighbors.Add(((neighborY * width) + neighborX) * 4);
                            touchesTile |= IsInsideTile(neighborX, neighborY, width, height);
                        }
                    }

                    if (touchesTile)
                    {
                        pixels.Add(new EdgeOverlayPixel(((y * width) + x) * 4, [.. neighbors]));
                    }
                }
            }
        }

        return [.. pixels];
    }

    private static bool IsInsideTile(int x, int y, int width, int height)
    {
        double halfWidth = width / 2.0;
        double halfHeight = height / 2.0;

        return (Math.Abs(x + 0.5 - halfWidth) / halfWidth) + (Math.Abs(y + 0.5 - halfHeight) / halfHeight) <= 1;
    }

    private static SKVertices MakeTerrainTileMesh()
    {
        SKPoint top = new(WorldTransform.TileHalfWidth, 0);
        SKPoint right = new(WorldTransform.TileWidth, WorldTransform.TileHalfHeight);
        SKPoint bottom = new(WorldTransform.TileHalfWidth, WorldTransform.TileHeight);
        SKPoint left = new(0, WorldTransform.TileHalfHeight);

        SKPoint[] positions = [top, right, bottom, top, bottom, left];

        return SkiaMemoryPressure.CreateVertices(positions);
    }

    private SpriteAtlas BuildCoastAtlas(MapTerrain terrain, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<SpriteAtlasSource.AbstractSprite> sprites = [.. GetCoastSprites(terrain.Borders, assets, leases)];
        SpriteAtlasSource.Plan plan = SpriteAtlasSource.CreatePlan(sprites);
        AtlasTexture texture = textureTracker.Add(coastAtlasTexturePart.Resolve(plan.Regions, AtlasTexture.Build));

        return SpriteAtlasSource.FromPlan(plan, texture).CreateAtlas();
    }

    private static IEnumerable<SpriteAtlasSource.AbstractSprite> GetCoastSprites(IReadOnlyList<MapTileBorder> borders, IAssetProvider assets, CleanupList leases)
    {
        Dictionary<AssetSpriteKey, Sprite> coastSprites = [];

        foreach (MapTileBorder border in borders)
        {
            if (border is MapTileBorder.Coast coast)
            {
                if (!coastSprites.TryGetValue(coast.CoastKey, out Sprite? coastSprite))
                {
                    coastSprite = leases.Add(assets.GetRequiredSprite(coast.CoastKey)).Value;
                    coastSprites[coast.CoastKey] = coastSprite;
                }

                Point center = WorldTransform.ToWorldPoint(coast.Position);

                yield return new SpriteAtlasSource.StaticSprite(
                    new AtlasTexture.RegionKey(coastSprite.Image, coastSprite.Image.Width, coastSprite.Image.Height),
                    center.X - coastSprite.Metadata.Width / 2.0,
                    center.Y - coastSprite.Metadata.Height / 2.0,
                    coastSprite.Metadata.Width);
            }
        }
    }

    private SpriteAtlas BuildRoadAtlas(MapTerrain terrain, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<SpriteAtlasSource.AbstractSprite> sprites = [.. GetRoadSprites(terrain.MapTiles, assets, leases)];
        SpriteAtlasSource.Plan plan = SpriteAtlasSource.CreatePlan(sprites);
        AtlasTexture texture = textureTracker.Add(roadAtlasTexturePart.Resolve(plan.Regions, AtlasTexture.Build));

        return SpriteAtlasSource.FromPlan(plan, texture).CreateAtlas();
    }

    private static IEnumerable<SpriteAtlasSource.AbstractSprite> GetRoadSprites(IReadOnlyList<MapTile> tiles, IAssetProvider assets, CleanupList leases)
    {
        Dictionary<AssetSpriteKey, Sprite> roadSprites = [];

        foreach (MapTile tile in tiles)
        {
            if (tile.RoadKey is not null)
            {
                if (!roadSprites.TryGetValue(tile.RoadKey, out Sprite? roadSprite))
                {
                    roadSprite = leases.Add(assets.GetRequiredSprite(tile.RoadKey)).Value;
                    roadSprites[tile.RoadKey] = roadSprite;
                }

                Point center = WorldTransform.ToWorldPoint(tile.Position);

                yield return new SpriteAtlasSource.StaticSprite(
                    new AtlasTexture.RegionKey(roadSprite.Image, roadSprite.Image.Width, roadSprite.Image.Height),
                    center.X - roadSprite.Metadata.Width / 2.0,
                    center.Y - roadSprite.Metadata.Height / 2.0,
                    roadSprite.Metadata.Width);
            }
        }
    }

    private static SKPath BuildMapClip(WorldMap map)
    {
        Point north = WorldTransform.ToWorldPoint(0, 0);
        Point east = WorldTransform.ToWorldPoint(map.Width - 1, 0);
        Point south = WorldTransform.ToWorldPoint(map.Width - 1, map.Height - 1);
        Point west = WorldTransform.ToWorldPoint(0, map.Height - 1);

        using SKPathBuilder builder = new();
        builder.MoveTo((float)north.X, (float)(north.Y - WorldTransform.TileHalfHeight));
        builder.LineTo((float)(east.X + WorldTransform.TileHalfWidth), (float)east.Y);
        builder.LineTo((float)south.X, (float)(south.Y + WorldTransform.TileHalfHeight));
        builder.LineTo((float)(west.X - WorldTransform.TileHalfWidth), (float)west.Y);
        builder.Close();

        return builder.Detach();
    }

    private ObjectLayer BuildObjectAtlas(IReadOnlyList<MapObject> objects, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<SpriteAtlasSource.AbstractSprite> sprites = [];
        List<int> depths = [];
        List<WorldFootprint> footprints = [];
        List<DirectSprite> directSprites = [];

        foreach (MapObject item in objects)
        {
            foreach (ObjectSprite sprite in GetObjectSprites(item, assets, leases))
            {
                switch (sprite)
                {
                    case ObjectSprite.Packed packed:
                        sprites.Add(packed.Sprite);
                        depths.Add(item.Depth);
                        footprints.Add(WorldObjectFog.GetFootprint(item));
                        break;

                    case ObjectSprite.Direct direct:
                        directSprites.Add(direct.Sprite);
                        break;
                }
            }
        }

        SpriteAtlasSource.Plan plan = SpriteAtlasSource.CreatePlan(sprites);
        AtlasTexture texture = textureTracker.Add(objectAtlasTexturePart.Resolve(plan.Regions, AtlasTexture.Build));

        return new ObjectLayer(SpriteAtlasSource.FromPlan(plan, texture).CreateAtlas(), [.. depths], [.. footprints], directSprites);
    }

    private static IEnumerable<ObjectSprite> GetObjectSprites(MapObject item, IAssetProvider assets, CleanupList leases)
    {
        Point center = WorldTransform.ToWorldPoint(item.Position);

        switch (item)
        {
            case MapTileFeature feature:
                yield return MakeStatic(feature.AssetKey, leases.Add(assets.GetRequiredSprite(feature.AssetKey)).Value, center);
                break;

            case ResourceNode { Growth: { } growth } resource:
                Animation growingAnimation = leases.Add(assets.GetRequiredAnimation(resource.AssetKey)).Value;
                AssetAnimationMetadata? nextMetadata = growth.NextKey is { } nextKey ? leases.Add(assets.GetRequiredAnimation(nextKey)).Value.Metadata : null;
                yield return new ObjectSprite.Direct(new DirectSprite.ResourceGrowth(
                    resource.AssetKey,
                    growth,
                    Seed: (resource.Position.X * 73856093) ^ (resource.Position.Y * 19349663),
                    center,
                    item.Depth,
                    ResourceGrowthRenderer.GetBounds(center, growingAnimation.Metadata, nextMetadata)) { FogFootprint = WorldObjectFog.GetFootprint(item) });
                break;

            case ResourceNode resource:
                Animation resourceAnimation = leases.Add(assets.GetRequiredAnimation(resource.AssetKey)).Value;
                yield return MakeAnimated(resource.AssetKey, resourceAnimation, Tile.GetAnchor(resource.Position, resourceAnimation.Metadata));
                break;

            case Bag bag:
                yield return MakeStatic(bag.AssetKey, leases.Add(assets.GetRequiredSprite(bag.AssetKey)).Value, center);
                break;

            case Rod rod:
                yield return MakeStatic(rod.AssetKey, leases.Add(assets.GetRequiredSprite(rod.AssetKey)).Value, center);
                break;

            case Tomb tomb:
                yield return MakeStatic(tomb.AssetKey, leases.Add(assets.GetRequiredSprite(tomb.AssetKey)).Value, center);
                break;

            case Fortification fortification:
                Animation fortificationAnimation = leases.Add(assets.GetRequiredAnimation(fortification.AssetKey)).Value;
                yield return MakeAnimated(fortification.AssetKey, fortificationAnimation, Footprint.GetAnchor(fortification.Footprint, fortificationAnimation.Metadata));
                break;

            case Site site:
                Animation siteAnimation = leases.Add(assets.GetRequiredAnimation(site.AssetKey)).Value;
                yield return MakeAnimated(site.AssetKey, siteAnimation, Footprint.GetAnchor(site.Footprint, siteAnimation.Metadata));
                break;

            case Landmark landmark:
                Animation landmarkAnimation = leases.Add(assets.GetRequiredAnimation(landmark.AssetKey)).Value;
                yield return MakeAnimated(landmark.AssetKey, landmarkAnimation, Footprint.GetAnchor(landmark.Footprint, landmarkAnimation.Metadata));
                break;

            case ObjectShadow objectShadow:
                Animation objectShadowAnimation = leases.Add(assets.GetRequiredAnimation(objectShadow.AssetKey)).Value;
                yield return MakeAnimated(objectShadow.AssetKey, objectShadowAnimation, Footprint.GetAnchor(objectShadow.Footprint, objectShadowAnimation.Metadata));
                break;

            case Mountain mountain:
                Sprite mountainSprite = leases.Add(assets.GetRequiredSprite(mountain.AssetKey)).Value;
                yield return MakeStatic(mountain.AssetKey, mountainSprite, Footprint.GetAnchor(mountain.Footprint));
                break;

            case LocationBanner locationBanner:
                Animation locationBannerAnimation = leases.Add(assets.GetRequiredAnimation(locationBanner.AssetKey)).Value;
                yield return MakeAnimated(locationBanner.AssetKey, locationBannerAnimation, Footprint.GetAnchor(locationBanner.Footprint, locationBannerAnimation.Metadata));
                break;

            case RuinBanner ruinBanner:
                Sprite ruinBannerSprite = leases.Add(assets.GetRequiredSprite(ruinBanner.AssetKey)).Value;
                yield return MakeStatic(ruinBanner.AssetKey, ruinBannerSprite, Footprint.GetAnchor(ruinBanner.Footprint));
                break;
        }

        yield break;

        ObjectSprite MakeStatic(AssetSpriteKey key, Sprite sprite, Point anchor)
        {
            double left = anchor.X + sprite.Metadata.OffsetX;
            double top = anchor.Y + sprite.Metadata.OffsetY;

            if (IsPackableSprite(sprite))
            {
                return new ObjectSprite.Packed(new SpriteAtlasSource.StaticSprite(MakeRegionKey(sprite), left, top, sprite.Metadata.Width));
            }
            else
            {
                double height = sprite.Image.Height * (sprite.Metadata.Width / (double)sprite.Image.Width);
                Rect bounds = new(left, top, sprite.Metadata.Width, height);

                return new ObjectSprite.Direct(new DirectSprite.Sprite(key, anchor, item.Depth, bounds, Opacity: 1.0) { FogFootprint = WorldObjectFog.GetFootprint(item) });
            }
        }

        ObjectSprite MakeAnimated(AssetAnimationKey key, Animation animation, Point anchor)
        {
            if (IsPackableAnimation(animation))
            {
                List<AtlasTexture.RegionKey> regions = [];
                List<Sprite> frames = [];

                for (int frameIndex = 0; frameIndex < animation.Metadata.FrameCount; frameIndex++)
                {
                    Sprite frame = animation[frameIndex];
                    regions.Add(MakeRegionKey(frame));
                    frames.Add(frame);
                }

                return new ObjectSprite.Packed(new SpriteAtlasSource.AnimatedSprite(regions, frames, animation.Metadata, anchor));
            }
            else
            {
                double left = anchor.X - (animation.Metadata.Width / 2.0);
                double top = anchor.Y - animation.Metadata.Height;
                Rect bounds = new(left, top, animation.Metadata.Width, animation.Metadata.Height);

                return new ObjectSprite.Direct(new DirectSprite.Animation(key, anchor, item.Depth, bounds, Opacity: 1.0) { FogFootprint = WorldObjectFog.GetFootprint(item) });
            }
        }

        static AtlasTexture.RegionKey MakeRegionKey(Sprite sprite)
        {
            return new AtlasTexture.RegionKey(sprite.Image, sprite.Image.Width, sprite.Image.Height);
        }

        static bool IsPackableSprite(Sprite sprite)
        {
            return sprite.Image.Width * sprite.Image.Height <= MaxPackedObjectPixels;
        }

        static bool IsPackableAnimation(Animation animation)
        {
            int pixels = 0;

            for (int index = 0; index < animation.Metadata.FrameCount; index++)
            {
                Sprite frame = animation[index];
                pixels += frame.Image.Width * frame.Image.Height;
            }

            return pixels <= MaxPackedObjectPixels;
        }
    }

    private IReadOnlyList<MountainCloudSprite> BuildMountainClouds(IReadOnlyList<MapObject> objects, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<MountainCloudSprite> clouds = [];

        foreach (MapObject item in objects)
        {
            if (item is MountainCloud cloud)
            {
                Sprite sprite = leases.Add(assets.GetRequiredSprite(cloud.MountainKey)).Value;
                SKImage mask = mountainCloudMaskPart.Resolve(objects, cloud.MountainKey, () => MountainClouds.BuildMask(sprite));

                clouds.Add(MountainClouds.BuildSprite(cloud, sprite, mask));
            }
        }

        return clouds;
    }

    private static IReadOnlyList<DirectSprite> MergeDirectSprites(DirectSpriteContent content)
    {
        List<DirectSprite> merged = [with(content.ObjectSprites.Count + content.ShieldSprites.Count)];
        int objectCursor = 0;
        int shieldCursor = 0;

        while (objectCursor < content.ObjectSprites.Count && shieldCursor < content.ShieldSprites.Count)
        {
            if (content.ObjectSprites[objectCursor].Depth <= content.ShieldSprites[shieldCursor].Depth)
            {
                merged.Add(content.ObjectSprites[objectCursor]);
                objectCursor++;
            }
            else
            {
                merged.Add(content.ShieldSprites[shieldCursor]);
                shieldCursor++;
            }
        }

        while (objectCursor < content.ObjectSprites.Count)
        {
            merged.Add(content.ObjectSprites[objectCursor]);
            objectCursor++;
        }

        while (shieldCursor < content.ShieldSprites.Count)
        {
            merged.Add(content.ShieldSprites[shieldCursor]);
            shieldCursor++;
        }

        return merged;
    }

    private static StackLayer BuildStackLayer(IReadOnlyList<MapObject> objects, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<StackSprite> stacks = [];
        List<DirectSprite> sprites = [];

        foreach (MapObject item in objects)
        {
            switch (item)
            {
                case Stack stack:
                    stacks.Add(new StackSprite(stack, GetStackBounds(stack, assets, leases)));
                    break;

                case CityShield cityShield:
                    Sprite cityShieldSprite = leases.Add(assets.GetRequiredSprite(cityShield.AssetKey)).Value;
                    Point center = Footprint.GetAnchor(cityShield.Footprint);
                    sprites.Add(new DirectSprite.Sprite(cityShield.AssetKey, center, cityShield.Depth, GetSpriteBounds(center, cityShieldSprite), Opacity: 1.0));
                    break;
            }
        }

        return new StackLayer(stacks, sprites);
    }

    private static Rect GetStackBounds(Stack stack, IAssetProvider assets, CleanupList leases)
    {
        Point center = WorldTransform.ToWorldPoint(stack.Position);
        Animation stackAnimation = leases.Add(assets.GetRequiredAnimation(stack.AssetKey)).Value;
        Sprite bannerSprite = leases.Add(assets.GetRequiredSprite(stack.BannerKey)).Value;
        Rect bounds = GetFrameBounds(center, stackAnimation.Metadata);

        bounds = bounds.Union(GetSpriteBounds(center, bannerSprite));

        if (stack.ShadowKey is not null)
        {
            Animation shadowAnimation = leases.Add(assets.GetRequiredAnimation(stack.ShadowKey)).Value;
            bounds = bounds.Union(GetFrameBounds(center, shadowAnimation.Metadata));
        }

        if (stack.AuraKey is not null)
        {
            Animation auraAnimation = leases.Add(assets.GetRequiredAnimation(stack.AuraKey)).Value;
            bounds = bounds.Union(GetFrameBounds(center, auraAnimation.Metadata));
        }

        return bounds;
    }

    private static Rect GetFrameBounds(Point center, AssetAnimationMetadata metadata)
    {
        return new Rect(center.X + metadata.OffsetX, center.Y + metadata.OffsetY, metadata.Width, metadata.Height);
    }

    private static Rect GetSpriteBounds(Point center, Sprite sprite)
    {
        double height = sprite.Image.Height * (sprite.Metadata.Width / (double)sprite.Image.Width);

        return new Rect(center.X + sprite.Metadata.OffsetX, center.Y + sprite.Metadata.OffsetY, sprite.Metadata.Width, height);
    }

    private static IReadOnlyList<HitTarget> BuildHitTargets(IReadOnlyList<MapObject> objects, IAssetProvider assets)
    {
        using CleanupList leases = new();

        List<HitTarget> targets = [];

        foreach (MapObject item in objects)
        {
            if (item is Stack stack)
            {
                Animation animation = leases.Add(assets.GetRequiredAnimation(stack.AssetKey)).Value;

                if (animation.HitMask is not null)
                {
                    Point center = WorldTransform.ToWorldPoint(stack.Position);

                    targets.Add(new HitTarget(stack.Position, GetFrameBounds(center, animation.Metadata), animation.HitMask));
                }
            }
        }

        return targets;
    }

    private static SKImage BuildMinimapTerrainImage(
        MapTerrain terrain,
        IReadOnlyList<GroundLayer> groundLayers,
        WaterLayer? water,
        SpriteAtlas coastAtlas,
        SpriteAtlas borderAtlas,
        SpriteAtlas roadAtlas,
        MinimapLayout layout)
    {
        int width = Math.Max(1, (int)Math.Ceiling(layout.Box.Width));
        int height = Math.Max(1, (int)Math.Ceiling(layout.Box.Height));

        SKImageInfo info = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        Rect visible = GetMinimapBounds(terrain.Map.Width, terrain.Map.Height);

        canvas.Save();
        PushMinimapTransform(canvas, layout);

        using (SKPaint paint = new() { IsAntialias = false })
        {
            Water.Draw(canvas, water, TimeSpan.Zero, zoom: 0, frameIndex: 0, visible: null);
            DrawAtlasFrame(canvas, paint, coastAtlas.Source, frameIndex: 0, visible);

            foreach (GroundLayer layer in groundLayers)
            {
                paint.Shader = layer.TerrainShader;
                layer.Mesh.Draw(canvas, SKBlendMode.Modulate, paint, visible: null);
            }

            paint.Shader = null;
            DrawAtlasFrame(canvas, paint, borderAtlas.Source, frameIndex: 0, visible);
            DrawAtlasFrame(canvas, paint, roadAtlas.Source, frameIndex: 0, visible);
        }

        canvas.Restore();

        return surface.CreateRasterImage();
    }

    private static SKImage BuildMinimapImage(MinimapContent content, MinimapLayout layout)
    {
        SKImageInfo info = new(content.ObjectsImage.Width, content.ObjectsImage.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info);
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        using (SKImageFilter blurFilter = SKImageFilter.CreateBlur(MinimapBlurStrength, MinimapBlurStrength))
        using (SKPaint blurPaint = new() { ImageFilter = blurFilter })
        {
            canvas.SaveLayer(blurPaint);
            canvas.DrawImage(content.ObjectsImage, 0, 0, RenderSamplingOptions.Nearest);
            DrawMinimapHiddenTiles(canvas, content.Minimap, layout);
            canvas.Restore();
        }

        return surface.CreateRasterImage();
    }

    private static void DrawAtlasFrame(SKCanvas canvas, SKPaint paint, SpriteAtlasSource source, int frameIndex, Rect visible)
    {
        SpriteAtlas atlas = source.CreateAtlas();
        atlas.UpdateAnimations(frameIndex, visible);
        atlas.Draw(canvas, paint, visible);
    }

    // Draws the objects the fog shows whose bounds intersect both rects: bounds is the whole minimap, cull the part
    // being drawn again.
    private static void DrawMinimapObjects(SKCanvas canvas, SKPaint paint, ObjectLayer objects, WorldObjectFog fog, IAssetProvider assets, Rect cull, Rect bounds)
    {
        SpriteAtlas atlas = objects.Atlas.Source.CreateAtlas();
        WorldFootprint[] footprints = objects.SpriteFootprints;
        SKRect boundsRect = bounds.ToSKRect();
        bool isCulled = cull != bounds;
        Func<int, bool>? isShown = fog.IsAllVisible && !isCulled
            ? null
            : index => (!isCulled || boundsRect.IntersectsWith(atlas.GetSpriteBounds(index))) && fog.IsVisible(footprints[index]);
        Rect visible = cull;

        atlas.UpdateAnimations(frameIndex: 0, visible);

        int packedCount = atlas.SpriteCount;
        int directCount = objects.DirectSprites.Count;
        int packedCursor = 0;
        int directCursor = 0;

        while (packedCursor < packedCount || directCursor < directCount)
        {
            int directDepth = directCursor < directCount ? objects.DirectSprites[directCursor].Depth : int.MaxValue;

            if (packedCursor < packedCount && objects.SpriteDepths[packedCursor] <= directDepth)
            {
                int start = packedCursor;

                while (packedCursor < packedCount && objects.SpriteDepths[packedCursor] <= directDepth)
                {
                    packedCursor++;
                }

                atlas.DrawRange(canvas, paint, visible, start, packedCursor - start, isShown);
            }
            else
            {
                DirectSprite sprite = objects.DirectSprites[directCursor];

                if (visible.Intersects(sprite.Bounds) && bounds.Intersects(sprite.Bounds) && sprite.IsShown(fog))
                {
                    WorldDirectSpriteRenderer.Draw(canvas, paint, assets, sprite, frameIndex: 0);
                }

                directCursor++;
            }
        }
    }

    private static MinimapLayout GetMinimapLayout(int mapWidth, int mapHeight)
    {
        return GetNativeLayout(mapWidth, mapHeight, GetMinimapNativeWidth(mapWidth, mapHeight));
    }

    // The layout of a minimap-style image (the minimap's, or the world map overlay's bigger one) of the given width.
    internal static MinimapLayout GetNativeLayout(int mapWidth, int mapHeight, double width)
    {
        return MinimapLayout.Create(mapWidth, mapHeight, new Rect(0, 0, width, width / 2.0));
    }

    internal static double GetMinimapNativeWidth(int mapWidth, int mapHeight)
    {
        return GetNativeWidth(mapWidth, mapHeight, MinimapNativeHalfWidth, MinimapMaxNativeWidth);
    }

    internal static double GetNativeWidth(int mapWidth, int mapHeight, double halfTileWidth, double maxWidth)
    {
        return Math.Max(2, Math.Min((mapWidth + mapHeight + 2) * halfTileWidth, maxWidth));
    }

    private static Rect GetMinimapBounds(int mapWidth, int mapHeight)
    {
        double left = -mapHeight * WorldTransform.TileHalfWidth;
        double right = mapWidth * WorldTransform.TileHalfWidth;
        double top = -WorldTransform.TileHalfHeight - MinimapCullMargin;
        double bottom = (mapWidth + mapHeight) * WorldTransform.TileHalfHeight;

        return new Rect(left, top, right - left, bottom - top);
    }

    private static void PushMinimapTransform(SKCanvas canvas, MinimapLayout layout)
    {
        Point origin = layout.CellToScreen(0, 0);

        canvas.Translate((float)origin.X, (float)origin.Y);
        canvas.Scale((float)(layout.HalfWidth / WorldTransform.TileHalfWidth), (float)(layout.HalfHeight / WorldTransform.TileHalfHeight));
    }

    private static void DrawMinimapHiddenTiles(SKCanvas canvas, MinimapState minimap, MinimapLayout layout)
    {
        // The overlap shrinks with the tiles on maps that hit the size cap, so the fog edge stays where it was.
        double overlap = MinimapTileOverlap * Math.Min(1.0, layout.HalfWidth / MinimapNativeHalfWidth);
        float halfWidth = (float)(layout.HalfWidth + overlap);
        float halfHeight = (float)(layout.HalfHeight + (overlap / 2.0));
        using SKPathBuilder builder = new();
        IReadOnlyList<WorldPosition> hidden = minimap.HiddenPositions;
        int index = 0;

        if (hidden is HiddenPositionList list)
        {
            // Straight from the fog bitmap's words: walking a million hidden positions one by one cost ~9 ms on a 1024 map.
            foreach ((int y, int firstX, int lastX) in list.EnumerateRuns())
            {
                AddRun(new WorldPosition(firstX, y), new WorldPosition(lastX, y));
            }

            index = hidden.Count;
        }

        // One shape per run of hidden tiles along a row instead of one diamond per tile (a large map has 100k).
        // The layout is 2:1 isometric and so is the enlarged diamond, so stepping along X moves parallel to two of its
        // edges and the diamonds of a run join into a parallelogram: the first tile's top and left corners and the
        // last tile's right and bottom corners.
        while (index < hidden.Count)
        {
            WorldPosition first = hidden[index];
            WorldPosition last = first;

            while (index + 1 < hidden.Count && hidden[index + 1] == last with { X = last.X + 1 })
            {
                last = hidden[++index];
            }

            index++;
            AddRun(first, last);
        }

        using SKPath path = builder.Detach();
        using SKPaint paint = new() { Color = SKColors.Black, BlendMode = SKBlendMode.DstOut };
        canvas.DrawPath(path, paint);

        void AddRun(WorldPosition first, WorldPosition last)
        {
            Point start = layout.CellToScreen(first.X, first.Y);
            Point end = layout.CellToScreen(last.X, last.Y);

            builder.MoveTo((float)start.X, (float)start.Y - halfHeight);
            builder.LineTo((float)end.X + halfWidth, (float)end.Y);
            builder.LineTo((float)end.X, (float)end.Y + halfHeight);
            builder.LineTo((float)start.X - halfWidth, (float)start.Y);
            builder.Close();
        }
    }
}
