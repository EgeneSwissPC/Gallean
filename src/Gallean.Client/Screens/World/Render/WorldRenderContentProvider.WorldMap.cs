using static Gallean.Client.WorldRenderContent;
using static Gallean.Client.WorldRenderState;
using Avalonia;
using Avalonia.Skia;
using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade: the full-screen world map (docs/world-map-overlay.md). Its image is the minimap's pipeline (terrain,
// visible objects, blur, hidden tiles) at a bigger size, built only while the overlay is open and dropped when it
// closes. The markers and the camera rectangle are drawn on top as vectors by the overlay.
internal sealed partial class WorldRenderContentProvider
{
    // 12 px per half tile keeps small maps sharp at the overlay's zoom; the cap holds a 1024x1024 map to a 4096x2048
    // image (32 MB per stage), about 2 px per half tile.
    internal const double WorldMapNativeHalfWidth = 12;
    internal const double WorldMapMaxNativeWidth = 4096;

    private WorldMapParts? worldMapParts;

    internal static double GetWorldMapNativeWidth(int mapWidth, int mapHeight)
    {
        return GetNativeWidth(mapWidth, mapHeight, WorldMapNativeHalfWidth, WorldMapMaxNativeWidth);
    }

    private static MinimapLayout GetWorldMapLayout(int mapWidth, int mapHeight)
    {
        return GetNativeLayout(mapWidth, mapHeight, GetWorldMapNativeWidth(mapWidth, mapHeight));
    }

    // Returns the world map image of the given state, or null when the provider's caches belong to another state (a
    // newer snapshot is being built; the caller retries with it). Runs on a worker thread, serialised with Build.
    public SKImage? GetWorldMapImage(WorldRenderState state, IAssetProvider assets)
    {
        lock (buildLock)
        {
            if (!ReferenceEquals(lastBuiltState, state) ||
                groundLayersPart.CachedValue is not { } groundLayers ||
                waterPart.CachedValue is not { } water ||
                coastAtlasPart.CachedValue is not { } coastAtlas ||
                borderAtlasPart.CachedValue is not { } borderAtlas ||
                roadAtlasPart.CachedValue is not { } roadAtlas ||
                objectAtlasPart.CachedValue is not { } objectLayer)
            {
                return null;
            }

            WorldMapParts parts = worldMapParts ??= new WorldMapParts();
            SKImage terrainImage = parts.Terrain.Resolve(state.Terrain, terrain => BuildMinimapTerrainImage(terrain, groundLayers, water.Layer, coastAtlas, borderAtlas, roadAtlas, GetWorldMapLayout(terrain.Map.Width, terrain.Map.Height)));
            SKImage objectsImage = parts.Objects.Resolve(terrainImage, objectLayer, state.ObjectFog, state.Minimap.MapWidth, state.Minimap.MapHeight, assets);

            return parts.Image.Resolve(new MinimapContent(objectsImage, state.Minimap), content => BuildMinimapImage(content, GetWorldMapLayout(content.Minimap.MapWidth, content.Minimap.MapHeight)));
        }
    }

    // The part of the world map an overlay zoomed in past the big image's resolution shows, drawn at screen resolution:
    // width x height pixels with the map placed by layout (pixel 0,0 = the overlay's top-left corner). Only the visible
    // ground chunks, atlas sprites and objects are drawn. Null like GetWorldMapImage.
    public SKImage? GetWorldMapDetailImage(WorldRenderState state, IAssetProvider assets, MinimapLayout layout, int width, int height)
    {
        lock (buildLock)
        {
            if (!ReferenceEquals(lastBuiltState, state) ||
                width <= 0 ||
                height <= 0 ||
                groundLayersPart.CachedValue is not { } groundLayers ||
                waterPart.CachedValue is not { } water ||
                coastAtlasPart.CachedValue is not { } coastAtlas ||
                borderAtlasPart.CachedValue is not { } borderAtlas ||
                roadAtlasPart.CachedValue is not { } roadAtlas ||
                objectAtlasPart.CachedValue is not { } objectLayer)
            {
                return null;
            }

            SKImageInfo info = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            Point origin = layout.CellToScreen(0, 0);
            double scaleX = layout.HalfWidth / WorldTransform.TileHalfWidth;
            double scaleY = layout.HalfHeight / WorldTransform.TileHalfHeight;
            Rect visible = new Rect(-origin.X / scaleX, -origin.Y / scaleY, width / scaleX, height / scaleY).Inflate(MinimapCullMargin);
            SKRect visibleRect = visible.ToSKRect();
            Rect bounds = GetMinimapBounds(state.Minimap.MapWidth, state.Minimap.MapHeight);
            SKImage content;

            using (SKSurface surface = SKSurface.Create(info))
            {
                SKCanvas canvas = surface.Canvas;
                canvas.Clear(SKColors.Transparent);
                canvas.Save();
                PushMinimapTransform(canvas, layout);

                using (SKPaint paint = new() { IsAntialias = false })
                {
                    Water.Draw(canvas, water.Layer, TimeSpan.Zero, zoom: 0, frameIndex: 0, visibleRect);
                    DrawAtlasFrame(canvas, paint, coastAtlas.Source, frameIndex: 0, visible);

                    foreach (GroundLayer layer in groundLayers)
                    {
                        paint.Shader = layer.TerrainShader;
                        layer.Mesh.Draw(canvas, SKBlendMode.Modulate, paint, visibleRect);
                    }

                    paint.Shader = null;
                    DrawAtlasFrame(canvas, paint, borderAtlas.Source, frameIndex: 0, visible);
                    DrawAtlasFrame(canvas, paint, roadAtlas.Source, frameIndex: 0, visible);
                    DrawMinimapObjects(canvas, paint, objectLayer, state.ObjectFog, assets, visible, bounds);
                }

                canvas.Restore();
                content = surface.CreateRasterImage();
            }

            return BuildMinimapImage(new MinimapContent(content, state.Minimap), layout);
        }
    }

    // Drops the world map images when the overlay closes (up to ~100 MB on a 1024 map).
    public void ReleaseWorldMap()
    {
        lock (buildLock)
        {
            worldMapParts = null;
        }
    }

    private sealed class WorldMapParts
    {
        public Part<MapTerrain, SKImage> Terrain { get; } = new();

        public MinimapObjects Objects { get; } = new(GetWorldMapLayout);

        public Part<MinimapContent, (SKImage, int, int, IReadOnlyList<WorldPosition>), SKImage> Image { get; } =
            new(static content => (content.ObjectsImage, content.Minimap.MapWidth, content.Minimap.MapHeight, content.Minimap.HiddenPositions));
    }
}
