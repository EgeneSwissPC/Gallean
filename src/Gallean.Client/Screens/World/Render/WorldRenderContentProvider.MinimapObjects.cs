using Avalonia;
using Avalonia.Skia;
using Gallean.Common;
using SkiaSharp;
using static Gallean.Client.WorldRenderContent;
using static Gallean.Client.WorldRenderLayout;

namespace Gallean.Client;

internal sealed partial class WorldRenderContentProvider
{
    // The minimap's terrain with the visible map objects on it, before the blur and the hidden tiles. The object atlas
    // holds every object, fogged or not, and drawing all of them (~120k on a well explored 1024x1024 map) cost ~15 ms
    // per step that revealed tiles. When only the fog changed, the previous image is copied and only the part where an
    // object can have appeared or disappeared is drawn again: the bounds of the sprites whose fog window (from
    // FogWindowMask.Padding tiles up and left of the footprint to its bottom-right corner) holds a tile whose fog
    // changed. Inside that pixel-aligned clip every sprite that touches it is drawn again in depth order, so the image
    // is the same as one drawn from scratch.
    private sealed class MinimapObjects(Func<int, int, MinimapLayout> getLayout)
    {
        // Inclusive tile bounds.
        private readonly record struct TileRect(int MinX, int MinY, int MaxX, int MaxY);

        private SKImage? image;
        private SKImage? terrainImage;
        private ObjectLayer? objects;
        private WorldObjectFog? fog;
        private int mapWidth;
        private int mapHeight;

        public SKImage Resolve(SKImage terrainImage, ObjectLayer objects, WorldObjectFog fog, int mapWidth, int mapHeight, IAssetProvider assets)
        {
            if (image is not null &&
                this.fog is not null &&
                ReferenceEquals(this.terrainImage, terrainImage) &&
                ReferenceEquals(this.objects, objects) &&
                this.mapWidth == mapWidth &&
                this.mapHeight == mapHeight)
            {
                if (ReferenceEquals(this.fog, fog))
                {
                    return image;
                }

                if (TryGetChangedTiles(this.fog, fog, out TileRect? changed))
                {
                    if (changed is { } tiles)
                    {
                        image = Update(image, terrainImage, objects, fog, mapWidth, mapHeight, tiles, assets, getLayout(mapWidth, mapHeight));
                    }

                    this.fog = fog;

                    return image;
                }
            }

            image = Build(terrainImage, objects, fog, mapWidth, mapHeight, assets, getLayout(mapWidth, mapHeight));
            this.terrainImage = terrainImage;
            this.objects = objects;
            this.fog = fog;
            this.mapWidth = mapWidth;
            this.mapHeight = mapHeight;

            return image;
        }

        private static SKImage Build(SKImage terrainImage, ObjectLayer objects, WorldObjectFog fog, int mapWidth, int mapHeight, IAssetProvider assets, MinimapLayout layout)
        {
            int width = Math.Max(1, (int)Math.Ceiling(layout.Box.Width));
            int height = Math.Max(1, (int)Math.Ceiling(layout.Box.Height));
            Rect bounds = GetMinimapBounds(mapWidth, mapHeight);

            SKImageInfo info = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKSurface surface = SKSurface.Create(info);
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            canvas.DrawImage(terrainImage, 0, 0, RenderSamplingOptions.Nearest);

            canvas.Save();
            PushMinimapTransform(canvas, layout);

            using (SKPaint paint = new() { IsAntialias = false })
            {
                DrawMinimapObjects(canvas, paint, objects, fog, assets, bounds, bounds);
            }

            canvas.Restore();

            return surface.CreateRasterImage();
        }

        private static SKImage Update(
            SKImage previous,
            SKImage terrainImage,
            ObjectLayer objects,
            WorldObjectFog fog,
            int mapWidth,
            int mapHeight,
            TileRect changed,
            IAssetProvider assets,
            MinimapLayout layout)
        {
            SKRect dirty = GetChangedSpriteBounds(objects, changed);

            if (dirty.IsEmpty)
            {
                return previous;
            }

            Point origin = layout.CellToScreen(0, 0);
            SKMatrix transform = SKMatrix.CreateScale((float)(layout.HalfWidth / WorldTransform.TileHalfWidth), (float)(layout.HalfHeight / WorldTransform.TileHalfHeight))
                .PostConcat(SKMatrix.CreateTranslation((float)origin.X, (float)origin.Y));
            SKRect mapped = transform.MapRect(dirty);
            SKRectI clip = SKRectI.Intersect(
                new SKRectI((int)Math.Floor(mapped.Left) - 1, (int)Math.Floor(mapped.Top) - 1, (int)Math.Ceiling(mapped.Right) + 1, (int)Math.Ceiling(mapped.Bottom) + 1),
                new SKRectI(0, 0, previous.Width, previous.Height));

            if (clip.IsEmpty || !transform.TryInvert(out SKMatrix inverse))
            {
                return previous;
            }

            // Every sprite that can touch a pixel of the clip, in world units.
            SKRect cull = inverse.MapRect(new SKRect(clip.Left, clip.Top, clip.Right, clip.Bottom));
            cull.Inflate(1, 1);

            SKImageInfo info = new(previous.Width, previous.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKSurface surface = SKSurface.Create(info);
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(previous, 0, 0, RenderSamplingOptions.Nearest);

            canvas.Save();
            canvas.ClipRect(new SKRect(clip.Left, clip.Top, clip.Right, clip.Bottom), SKClipOperation.Intersect, antialias: false);
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(terrainImage, 0, 0, RenderSamplingOptions.Nearest);
            PushMinimapTransform(canvas, layout);

            using (SKPaint paint = new() { IsAntialias = false })
            {
                DrawMinimapObjects(canvas, paint, objects, fog, assets, new Rect(cull.Left, cull.Top, cull.Width, cull.Height), GetMinimapBounds(mapWidth, mapHeight));
            }

            canvas.Restore();

            return surface.CreateRasterImage();
        }

        // The union of the bounds of the sprites whose visibility can depend on a tile in the changed tile rect.
        private static SKRect GetChangedSpriteBounds(ObjectLayer objects, TileRect changed)
        {
            SKRect dirty = SKRect.Empty;
            WorldFootprint[] footprints = objects.SpriteFootprints;

            for (int index = 0; index < footprints.Length; index++)
            {
                if (IsWindowTouching(footprints[index], changed))
                {
                    dirty = Union(dirty, objects.Atlas.GetSpriteBounds(index));
                }
            }

            foreach (DirectSprite sprite in objects.DirectSprites)
            {
                if (sprite.FogFootprint is not { } footprint || IsWindowTouching(footprint, changed))
                {
                    dirty = Union(dirty, sprite.Bounds.ToSKRect());
                }
            }

            return dirty;

            static SKRect Union(SKRect rect, SKRect other)
            {
                if (rect.IsEmpty)
                {
                    return other;
                }

                rect.Union(other);

                return rect;
            }
        }

        private static bool IsWindowTouching(WorldFootprint footprint, TileRect tiles)
        {
            WorldPosition topLeft = footprint.TopLeft;

            return topLeft.X - FogWindowMask.Padding <= tiles.MaxX &&
                   topLeft.X + footprint.Width - 1 >= tiles.MinX &&
                   topLeft.Y - FogWindowMask.Padding <= tiles.MaxY &&
                   topLeft.Y + footprint.Height - 1 >= tiles.MinY;
        }

        // The tile rect holding every tile whose fog differs; null when none does. False when the two can't be compared
        // (the fog was switched on or off, or the map size changed).
        private static bool TryGetChangedTiles(WorldObjectFog previous, WorldObjectFog current, out TileRect? changed)
        {
            changed = null;

            if (previous.Fog is not { } before || current.Fog is not { } after || before.Width != after.Width || before.Height != after.Height)
            {
                return false;
            }

            ReadOnlySpan<ulong> beforeWords = before.GetWords();
            ReadOnlySpan<ulong> afterWords = after.GetWords();
            int width = before.Width;
            long bitCount = (long)width * before.Height;
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;

            for (int index = 0; index < beforeWords.Length; index++)
            {
                ulong difference = beforeWords[index] ^ afterWords[index];

                while (difference != 0)
                {
                    long bit = ((long)index * 64) + System.Numerics.BitOperations.TrailingZeroCount(difference);
                    difference &= difference - 1;

                    if (bit >= bitCount)
                    {
                        break;
                    }

                    int y = (int)(bit / width);
                    int x = (int)(bit % width);
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }

            if (minX <= maxX)
            {
                changed = new TileRect(minX, minY, maxX, maxY);
            }

            return true;
        }
    }
}
