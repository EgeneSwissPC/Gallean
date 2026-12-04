using Avalonia;
using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade (docs/mine-level-art.md, "Mana sources"): the "magical growth" look of a mana source while an
// upgrade runs (also paused), drawn at runtime with Skia instead of baked art: a glowing isometric rune ring on the
// ground (back half behind the source, front half in front), the next level's animation as a tinted ghost whose
// opacity is the upgrade progress (with a gentle pulse), the current level pulsing slightly brighter, and small
// sparkles rising. Ported from the approved prototype ~/work/gallean-tools/art/mana/ghost_growth.py (RING=1); all
// sizes are logical world units derived from the sprites. Only nodes with an upgrade become this direct sprite, so
// every other resource node stays in the object atlas.
internal static class ResourceGrowthRenderer
{
    // Prototype canvas = 1.15 x the wider sprite; ring = 0.94 x canvas wide, 0.3 x canvas high (RY = 0.15 W).
    private const double CanvasScale = 1.15;
    private const double RingRadiusX = 0.47 * CanvasScale;
    private const double RingRadiusY = 0.15 * CanvasScale;
    // The source's base stands slightly in front of the ring centre.
    private const double BaseBelowCentre = 0.45;
    private const int SparkleCount = 28;

    public readonly record struct Pulse(double Value, double Loop);

    // Ghost opacity = progress x (0.75 + 0.25 pulse), clamped to 0-1.
    public static double GetGhostOpacity(double progress, double pulse)
    {
        return Math.Clamp(progress * (0.75 + (0.25 * pulse)), 0, 1);
    }

    // Two pulses per animation loop; frameIndex keeps counting, so the time base never jumps.
    public static Pulse GetPulse(int frameIndex, int frameCount)
    {
        double loop = frameIndex / (double)Math.Max(1, frameCount);

        return new Pulse(0.5 + (0.5 * Math.Sin(2 * Math.PI * 2 * loop)), loop);
    }

    public static Rect GetBounds(Point center, AssetAnimationMetadata current, AssetAnimationMetadata? next)
    {
        double width = Math.Max(current.Width, next?.Width ?? 0);
        double height = Math.Max(current.Height, next?.Height ?? 0);
        double baseY = center.Y + current.OffsetY + current.Height;
        double rx = (RingRadiusX * width) + 3;
        double ry = RingRadiusY * width;
        double left = Math.Min(center.X - rx, center.X + Math.Min(current.OffsetX, next?.OffsetX ?? current.OffsetX));
        double right = Math.Max(center.X + rx, center.X + Math.Max(current.OffsetX + current.Width, next is { } nextValue ? nextValue.OffsetX + nextValue.Width : 0));
        double top = Math.Min(center.Y + Math.Min(current.OffsetY, next?.OffsetY ?? current.OffsetY), baseY - height - (2 * ry)) - 4;
        double bottom = baseY + (2 * ry) + 4;

        return new Rect(left, top, right - left, bottom - top);
    }

    public static void Draw(SKCanvas canvas, IAssetProvider assets, WorldRenderContent.DirectSprite.ResourceGrowth growth, int frameIndex)
    {
        using AssetCache<Animation>.Lease currentLease = assets.GetRequiredAnimation(growth.Key);
        using AssetCache<Animation>.Lease? nextLease = growth.Growth.NextKey is { } nextKey ? assets.GetRequiredAnimation(nextKey) : null;

        Animation current = currentLease.Value;
        Animation? next = nextLease?.Value;
        AssetAnimationMetadata metadata = current.Metadata;
        Point center = growth.Anchor;
        SKColor ring = growth.Growth.RingColor;
        Pulse pulse = GetPulse(frameIndex, metadata.FrameCount);

        double width = Math.Max(metadata.Width, next?.Metadata.Width ?? 0);
        double height = Math.Max(metadata.Height, next?.Metadata.Height ?? 0);
        double baseY = center.Y + metadata.OffsetY + metadata.Height;
        double cx = center.X + metadata.OffsetX + (metadata.Width / 2.0);
        double rx = RingRadiusX * width;
        double ry = RingRadiusY * width;
        double cy = baseY - (BaseBelowCentre * ry);
        // Tint toward the ring colour, like the prototype's TINT = (colour - 120) x 0.3.
        float tintR = (ring.Red - 120) * 0.3f / 255f;
        float tintG = (ring.Green - 120) * 0.3f / 255f;
        float tintB = (ring.Blue - 120) * 0.3f / 255f;

        DrawRing(canvas, ring, cx, cy, rx, ry, pulse.Value, front: false);

        if (next is not null)
        {
            double ghostOpacity = GetGhostOpacity(growth.Growth.Progress, pulse.Value);

            if (ghostOpacity > 0.005)
            {
                using SKPaint ghostPaint = SkiaHelpers.MakeImagePaint();
                using SKColorFilter ghostFilter = SKColorFilter.CreateColorMatrix(
                [
                    1.15f, 0, 0, 0, tintR,
                    0, 1.15f, 0, 0, tintG,
                    0, 0, 1.15f, 0, tintB,
                    0, 0, 0, (float)ghostOpacity, 0
                ]);
                ghostPaint.ColorFilter = ghostFilter;
                DrawFrame(canvas, ghostPaint, next.FrameByIndex(frameIndex, looping: true), center);
            }
        }

        using (SKPaint currentPaint = SkiaHelpers.MakeImagePaint())
        {
            float gain = 1 + (0.15f * (float)pulse.Value);
            float tint = 0.6f * (float)pulse.Value;
            using SKColorFilter currentFilter = SKColorFilter.CreateColorMatrix(
            [
                gain, 0, 0, 0, tintR * tint,
                0, gain, 0, 0, tintG * tint,
                0, 0, gain, 0, tintB * tint,
                0, 0, 0, 1, 0
            ]);
            currentPaint.ColorFilter = currentFilter;
            DrawFrame(canvas, currentPaint, current.FrameByIndex(frameIndex, looping: true), center);
        }

        DrawSparkles(canvas, ring, growth.Seed, cx, baseY + ry, width * CanvasScale, height + (2 * ry), pulse.Loop);
        DrawRing(canvas, ring, cx, cy, rx, ry, pulse.Value, front: true);
    }

    private static void DrawFrame(SKCanvas canvas, SKPaint paint, Sprite frame, Point center)
    {
        double x = center.X + frame.Metadata.OffsetX;
        double y = center.Y + frame.Metadata.OffsetY;
        double height = frame.Image.Height * (frame.Metadata.Width / (double)frame.Image.Width);
        SKRect destination = new((float)x, (float)y, (float)(x + frame.Metadata.Width), (float)(y + height));

        canvas.DrawImage(frame.Image, destination, RenderSamplingOptions.Linear, paint);
    }

    private static void DrawRing(SKCanvas canvas, SKColor colour, double cx, double cy, double rx, double ry, double pulse, bool front)
    {
        // Back half = the upper arc (180-360 degrees, y grows downwards), front half = the lower arc.
        float start = front ? 0 : 180;
        byte alpha = (byte)Math.Clamp(140 + (100 * pulse), 0, 255);
        SKRect outer = new((float)(cx - rx), (float)(cy - ry), (float)(cx + rx), (float)(cy + ry));
        SKRect inner = new((float)(cx - (rx * 0.86)), (float)(cy - (ry * 0.86)), (float)(cx + (rx * 0.86)), (float)(cy + (ry * 0.86)));
        SKColor bright = new((byte)Math.Min(255, colour.Red + 50), (byte)Math.Min(255, colour.Green + 50), (byte)Math.Min(255, colour.Blue + 50));

        using SKPaint paint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };

        // Glow: wide blurred strokes under the crisp ones.
        using (SKMaskFilter blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.2f))
        {
            paint.MaskFilter = blur;
            paint.StrokeWidth = 3.0f;
            paint.Color = colour.WithAlpha((byte)(alpha * 0.6));
            canvas.DrawArc(outer, start, 180, useCenter: false, paint);
            paint.StrokeWidth = 1.8f;
            paint.Color = colour.WithAlpha((byte)(alpha * 0.3));
            canvas.DrawArc(inner, start, 180, useCenter: false, paint);
            paint.MaskFilter = null;
        }

        paint.StrokeWidth = 1.4f;
        paint.Color = colour.WithAlpha(alpha);
        canvas.DrawArc(outer, start, 180, useCenter: false, paint);
        paint.StrokeWidth = 0.6f;
        paint.Color = colour.WithAlpha((byte)(alpha / 2));
        canvas.DrawArc(inner, start, 180, useCenter: false, paint);

        // Rune marks: 16 short strokes on the ring, each half in its own pass.
        paint.StrokeWidth = 0.6f;
        paint.Color = bright.WithAlpha(alpha);

        for (int index = 0; index < 16; index++)
        {
            double angle = 2 * Math.PI * index / 16;

            if ((Math.Sin(angle) > 0) != front)
            {
                continue;
            }

            float x = (float)(cx + (rx * 0.93 * Math.Cos(angle)));
            float y = (float)(cy + (ry * 0.93 * Math.Sin(angle)));
            canvas.DrawLine(x - 1.0f, y - 0.75f, x + 1.0f, y + 0.75f, paint);
        }
    }

    private static void DrawSparkles(SKCanvas canvas, SKColor colour, int seed, double cx, double bottom, double width, double height, double loop)
    {
        SKColor bright = new((byte)Math.Min(255, colour.Red + 70), (byte)Math.Min(255, colour.Green + 70), (byte)Math.Min(255, colour.Blue + 70));
        Random random = new(seed);

        using SKPaint glow = new() { IsAntialias = true, Color = bright.WithAlpha(90) };
        using SKPaint core = new() { IsAntialias = true, Color = bright };

        for (int index = 0; index < SparkleCount; index++)
        {
            double x = cx + ((random.NextDouble() * 0.6) - 0.3) * width;
            double start = random.NextDouble();
            double speed = 0.5 + (random.NextDouble() * 0.7);
            double rise = (start + (loop * speed)) % 1;
            double y = bottom - (height * rise * 0.9);
            // Fade in at the bottom and out at the top.
            byte alpha = (byte)(255 * Math.Clamp(Math.Min(rise * 6, (1 - rise) * 4), 0, 1));

            glow.Color = bright.WithAlpha((byte)(alpha * 0.35));
            core.Color = bright.WithAlpha(alpha);
            canvas.DrawCircle((float)x, (float)y, 1.3f, glow);
            canvas.DrawCircle((float)x, (float)y, 0.55f, core);
        }
    }
}
