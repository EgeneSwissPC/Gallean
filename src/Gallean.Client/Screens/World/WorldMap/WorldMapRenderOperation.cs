using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade: draws the world map overlay's map (docs/world-map-overlay.md).
internal sealed class WorldMapRenderOperation(
    Rect bounds,
    SKImage image,
    MinimapLayout imageLayout,
    MinimapState minimap,
    MinimapLayout layout,
    IReadOnlyList<Point> viewportCells,
    IDisposable? contentLease) : ICustomDrawOperation
{
    public Rect Bounds => bounds;

    public SKImage? Detail { get; init; }

    public MinimapLayout DetailLayout { get; init; }

    // Phase 2: the land ownership tint (one pixel per tile) and the army picked in the army list.
    public SKImage? Ownership { get; init; }

    public WorldPosition? Highlight { get; init; }

    public bool HitTest(Point point)
    {
        return bounds.Contains(point);
    }

    public bool Equals(ICustomDrawOperation? other)
    {
        return ReferenceEquals(this, other);
    }

    public void Dispose()
    {
        contentLease?.Dispose();
    }

    public void Render(ImmediateDrawingContext context)
    {
        using ISkiaSharpApiLease lease = context.GetSkiaApiLease();

        SKCanvas canvas = lease.SkCanvas;

        canvas.Save();
        canvas.ClipRect(bounds.ToSKRect(), antialias: false);
        canvas.Clear(SKColors.Black);
        MinimapRenderer.RenderWorldMap(canvas, image, imageLayout, minimap, layout, viewportCells, WorldMapVisual.MarkerScale, Detail, DetailLayout, Ownership, Highlight);
        canvas.Restore();
    }
}
