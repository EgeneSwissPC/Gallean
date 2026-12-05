using Avalonia;
using Avalonia.Skia;
using SkiaSharp;

namespace Gallean.Client;

internal sealed class MinimapRenderer
{
    private const double CapitalHalfWidth = 8.0;
    private const double CityHalfWidth = 5.5;
    private const double RuinHalfWidth = 3.25;
    private const double SiteHalfWidth = 2.5;
    private const double ResourceHalfWidth = 2.5;
    private const double ResourceHalfHeight = 3.75;
    private const double StackRadius = 2.5;
    private const double OutlineWidth = 1.5;
    private const double InsetWidth = 1.0;

    public void Render(
        SKCanvas canvas,
        WorldRenderContent content,
        MinimapState minimap,
        MinimapLayout layout,
        IReadOnlyList<Point> viewportCells)
    {
        SKRect destination = new(
            (float)layout.Box.X,
            (float)layout.Box.Y,
            (float)layout.Box.Right,
            (float)layout.Box.Bottom);

        using SKPaint image = SkiaHelpers.MakeImagePaint();
        canvas.DrawImage(content.MinimapImage, destination, RenderSamplingOptions.Linear, image);

        DrawMarkers(canvas, minimap, layout, 1.0);
        DrawViewport(canvas, layout, viewportCells, 1.5);
    }

    // Gallean Upgrade: the world map overlay (docs/world-map-overlay.md) draws a minimap-style image at its own zoom
    // and pan, with bigger markers. imageLayout is the image's own layout; its box maps onto layout.Box.
    public static void RenderWorldMap(
        SKCanvas canvas,
        SKImage image,
        MinimapLayout imageLayout,
        MinimapState minimap,
        MinimapLayout layout,
        IReadOnlyList<Point> viewportCells,
        double markerScale,
        SKImage? detail = null,
        MinimapLayout detailLayout = default,
        SKImage? ownership = null,
        WorldPosition? highlight = null)
    {
        SKRect source = new(0, 0, (float)imageLayout.Box.Width, (float)imageLayout.Box.Height);
        SKRect destination = new((float)layout.Box.X, (float)layout.Box.Y, (float)layout.Box.Right, (float)layout.Box.Bottom);

        using SKPaint paint = SkiaHelpers.MakeImagePaint();
        canvas.DrawImage(image, source, destination, RenderSamplingOptions.Linear, paint);

        // A sharper picture of the part the zoomed map showed when it was drawn, moved to where that part is now.
        if (detail is not null && detailLayout.HalfWidth > 0)
        {
            double scale = layout.HalfWidth / detailLayout.HalfWidth;
            Point origin = layout.CellToScreen(0, 0);
            Point detailOrigin = detailLayout.CellToScreen(0, 0);
            float left = (float)(origin.X - detailOrigin.X * scale);
            float top = (float)(origin.Y - detailOrigin.Y * scale);
            SKRect detailDestination = new(left, top, left + (float)(detail.Width * scale), top + (float)(detail.Height * scale));

            canvas.DrawImage(detail, detailDestination, RenderSamplingOptions.Linear, paint);
        }

        // Phase 2: the land ownership layer, one pixel per tile, laid onto the diamond (tile x,y covers x-0.5..x+0.5).
        if (ownership is not null)
        {
            Point origin = layout.CellToScreen(-0.5, -0.5);
            SKMatrix matrix = new(
                (float)layout.HalfWidth, (float)-layout.HalfWidth, (float)origin.X,
                (float)layout.HalfHeight, (float)layout.HalfHeight, (float)origin.Y,
                0, 0, 1);

            canvas.Save();
            canvas.Concat(in matrix);
            canvas.DrawImage(ownership, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
            canvas.Restore();
        }

        DrawMarkers(canvas, minimap, layout, markerScale);
        DrawViewport(canvas, layout, viewportCells, 2.0);

        // Phase 2: a ring around the army picked in the army list.
        if (highlight is { } cell)
        {
            Point center = layout.CellToScreen(cell.X, cell.Y);
            float radius = (float)Math.Max(StackRadius * markerScale + 6, layout.HalfWidth * 1.2);
            using SKPaint ring = SkiaHelpers.MakeAntialiasStrokePaint(Theme.Minimap.ViewportColor, 2.0);
            canvas.DrawCircle((float)center.X, (float)center.Y, radius, ring);
        }
    }

    // Phase 2: one marker for the world map's legend, drawn exactly like on the map.
    public static void DrawLegendMarker(SKCanvas canvas, MinimapState.MarkerType type, Point center, Avalonia.Media.Color color, double scale)
    {
        DrawMarkers(canvas, new MinimapState(1, 1, [], [new MinimapState.Marker(new WorldPosition(0, 0), color, type)]), new MinimapLayout(new Rect(center, new Size(1, 1)), 1, 1, center.X, center.Y, 1, 0.5), scale);
    }

    private static void DrawMarkers(SKCanvas canvas, MinimapState minimap, MinimapLayout layout, double scale)
    {
        SKRect clip = canvas.LocalClipBounds;
        float reach = (float)(CapitalHalfWidth * scale + OutlineWidth * scale);

        using SKPaint fill = SkiaHelpers.MakeAntialiasFillPaint(Theme.Minimap.MarkerOutlineColor);
        using SKPaint outline = SkiaHelpers.MakeAntialiasStrokePaint(Theme.Minimap.MarkerOutlineColor, OutlineWidth);
        using SKPaint inset = SkiaHelpers.MakeAntialiasStrokePaint(Theme.Minimap.CapitalInsetColor, InsetWidth);

        foreach (MinimapState.Marker marker in minimap.Markers)
        {
            Point center = layout.CellToScreen(marker.Position.X, marker.Position.Y);

            // The zoomed world map shows a part of the map: skip markers outside it.
            if (center.X < clip.Left - reach || center.X > clip.Right + reach || center.Y < clip.Top - reach || center.Y > clip.Bottom + reach)
            {
                continue;
            }

            fill.Color = marker.Color.ToSKColor();
            bool scaled = scale != 1.0;

            if (scaled)
            {
                canvas.Save();
                canvas.Translate((float)center.X, (float)center.Y);
                canvas.Scale((float)scale);
                center = default;
            }

            switch (marker.Type)
            {
                case MinimapState.MarkerType.Capital:
                    DrawFortification(canvas, center, CapitalHalfWidth, fill, outline, inset);
                    break;

                case MinimapState.MarkerType.City:
                    DrawFortification(canvas, center, CityHalfWidth, fill, outline, null);
                    break;

                case MinimapState.MarkerType.Ruin:
                    DrawRuin(canvas, center, fill, outline);
                    break;

                case MinimapState.MarkerType.Site:
                    DrawSite(canvas, center, fill, outline);
                    break;

                case MinimapState.MarkerType.Resource:
                    DrawResource(canvas, center, fill, outline);
                    break;

                case MinimapState.MarkerType.Stack:
                    DrawStack(canvas, center, fill, outline);
                    break;
            }

            if (scaled)
            {
                canvas.Restore();
            }
        }
    }

    private static void DrawFortification(
        SKCanvas canvas,
        Point center,
        double halfWidth,
        SKPaint fill,
        SKPaint outline,
        SKPaint? inset)
    {
        using SKPath diamond = MakeRhombus(center, halfWidth, halfWidth * 0.75);

        canvas.DrawPath(diamond, outline);
        canvas.DrawPath(diamond, fill);

        if (inset is not null)
        {
            double innerHalfWidth = halfWidth - OutlineWidth - InsetWidth / 2.0;
            using SKPath inner = MakeRhombus(center, innerHalfWidth, innerHalfWidth * 0.75);
            canvas.DrawPath(inner, inset);
        }
    }

    private static void DrawRuin(SKCanvas canvas, Point center, SKPaint fill, SKPaint outline)
    {
        using SKPath triangle = MakeTriangle(center, RuinHalfWidth);

        canvas.DrawPath(triangle, outline);
        canvas.DrawPath(triangle, fill);
    }

    private static void DrawSite(SKCanvas canvas, Point center, SKPaint fill, SKPaint outline)
    {
        using SKPath square = MakeSquare(center, SiteHalfWidth);

        canvas.DrawPath(square, outline);
        canvas.DrawPath(square, fill);
    }

    private static void DrawResource(SKCanvas canvas, Point center, SKPaint fill, SKPaint outline)
    {
        using SKPath gem = MakeRhombus(center, ResourceHalfWidth, ResourceHalfHeight);

        canvas.DrawPath(gem, outline);
        canvas.DrawPath(gem, fill);
    }

    private static void DrawStack(SKCanvas canvas, Point center, SKPaint fill, SKPaint outline)
    {
        canvas.DrawCircle((float)center.X, (float)center.Y, (float)StackRadius, outline);
        canvas.DrawCircle((float)center.X, (float)center.Y, (float)StackRadius, fill);
    }

    private static SKPath MakeRhombus(Point center, double halfWidth, double halfHeight)
    {
        float x = (float)center.X;
        float y = (float)center.Y;
        float width = (float)halfWidth;
        float height = (float)halfHeight;
        using SKPathBuilder builder = new();

        builder.MoveTo(x, y - height);
        builder.LineTo(x + width, y);
        builder.LineTo(x, y + height);
        builder.LineTo(x - width, y);
        builder.Close();

        return builder.Detach();
    }

    private static SKPath MakeSquare(Point center, double halfWidth)
    {
        float x = (float)center.X;
        float y = (float)center.Y;
        float width = (float)halfWidth;
        using SKPathBuilder builder = new();

        builder.MoveTo(x - width, y - width);
        builder.LineTo(x + width, y - width);
        builder.LineTo(x + width, y + width);
        builder.LineTo(x - width, y + width);
        builder.Close();

        return builder.Detach();
    }

    private static SKPath MakeTriangle(Point center, double halfWidth)
    {
        float x = (float)center.X;
        float y = (float)center.Y;
        float width = (float)halfWidth;
        float height = (float)(halfWidth * 0.85);
        using SKPathBuilder builder = new();

        builder.MoveTo(x, y - height);
        builder.LineTo(x + width, y + height);
        builder.LineTo(x - width, y + height);
        builder.Close();

        return builder.Detach();
    }

    private static void DrawViewport(SKCanvas canvas, MinimapLayout layout, IReadOnlyList<Point> viewportCells, double width)
    {
        if (viewportCells.Count < 2)
        {
            return;
        }

        using SKPaint paint = SkiaHelpers.MakeStrokePaint(Theme.Minimap.ViewportColor, width);

        for (int index = 0; index < viewportCells.Count; index++)
        {
            Point fromCell = viewportCells[index];
            Point toCell = viewportCells[(index + 1) % viewportCells.Count];
            Point from = layout.CellToScreen(fromCell.X, fromCell.Y);
            Point to = layout.CellToScreen(toCell.X, toCell.Y);

            canvas.DrawLine((float)from.X, (float)from.Y, (float)to.X, (float)to.Y, paint);
        }
    }
}
