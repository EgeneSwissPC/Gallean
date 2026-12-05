using Avalonia;
using Avalonia.Controls;

namespace Gallean.Client;

// Gallean Upgrade (docs/world-map-overlay.md, phase 2): places the hover label just under the pointer, centred on it,
// and keeps it inside the map area (flipped above the pointer near the bottom edge).
internal sealed class WorldMapHoverPanel : Panel
{
    public const double Gap = 18.0;

    public static readonly StyledProperty<Point> PointProperty =
        AvaloniaProperty.Register<WorldMapHoverPanel, Point>(nameof(Point));

    static WorldMapHoverPanel()
    {
        AffectsArrange<WorldMapHoverPanel>(PointProperty);
    }

    public Point Point
    {
        get => GetValue(PointProperty);
        set => SetValue(PointProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (Control child in Children)
        {
            child.Measure(Size.Infinity);
        }

        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (Control child in Children)
        {
            child.Arrange(new Rect(GetLabelPosition(Point, child.DesiredSize, finalSize), child.DesiredSize));
        }

        return finalSize;
    }

    internal static Point GetLabelPosition(Point pointer, Size label, Size area)
    {
        double x = Math.Clamp(pointer.X - label.Width / 2.0, 0, Math.Max(0, area.Width - label.Width));
        double y = pointer.Y + Gap;

        if (y + label.Height > area.Height)
        {
            y = pointer.Y - Gap - label.Height;
        }

        return new Point(x, Math.Max(0, y));
    }
}
