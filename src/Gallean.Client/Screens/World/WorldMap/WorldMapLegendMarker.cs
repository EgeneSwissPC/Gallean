using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;

namespace Gallean.Client;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): one marker shape of the world map's legend, drawn by the same
// code as the markers on the map.
internal sealed class WorldMapLegendMarker : Control
{
    public static readonly StyledProperty<MinimapState.MarkerType> TypeProperty =
        AvaloniaProperty.Register<WorldMapLegendMarker, MinimapState.MarkerType>(nameof(Type));

    public static readonly StyledProperty<Color> MarkerColorProperty =
        AvaloniaProperty.Register<WorldMapLegendMarker, Color>(nameof(MarkerColor), Colors.White);

    static WorldMapLegendMarker()
    {
        AffectsRender<WorldMapLegendMarker>(TypeProperty, MarkerColorProperty);
    }

    public MinimapState.MarkerType Type
    {
        get => GetValue(TypeProperty);
        set => SetValue(TypeProperty, value);
    }

    public Color MarkerColor
    {
        get => GetValue(MarkerColorProperty);
        set => SetValue(MarkerColorProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        // Ruins, sites and resources have fixed colours on the map; the others take the owner's colour.
        Color color = Type switch
        {
            MinimapState.MarkerType.Ruin => Gallean.Client.Theme.Minimap.RuinColor,
            MinimapState.MarkerType.Site => Gallean.Client.Theme.Minimap.SiteColor,
            MinimapState.MarkerType.Resource => Gallean.Client.Theme.Minimap.GoldColor,
            _ => MarkerColor
        };

        context.Custom(new Operation(new Rect(Bounds.Size), Type, color));
    }

    private sealed class Operation(Rect bounds, MinimapState.MarkerType type, Color color) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point point) => false;

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            using ISkiaSharpApiLease lease = context.GetSkiaApiLease();

            MinimapRenderer.DrawLegendMarker(lease.SkCanvas, type, bounds.Center, color, WorldMapVisual.MarkerScale);
        }
    }
}
