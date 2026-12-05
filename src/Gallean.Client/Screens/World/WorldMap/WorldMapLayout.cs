using Avalonia;
using Gallean.Common;

namespace Gallean.Client;

// Gallean Upgrade: where the map sits inside the world map overlay (docs/world-map-overlay.md). At zoom 1 the whole
// map diamond fits the largest 2:1 box of the viewport (the minimap's own fit); zooming scales it around CenterCell,
// the fractional cell shown in the middle of the viewport. Coordinates are relative to the overlay's map area.
internal readonly record struct WorldMapLayout(Rect Viewport, int MapWidth, int MapHeight, double Zoom, Point CenterCell)
{
    public const double MinZoom = 1.0;
    public const double ZoomStepFactor = 1.25;

    // Zoomed in fully a tile is this many pixels wide on screen (at least MinMaxZoom times the fit).
    private const double MaxTileHalfWidth = 14.0;
    private const double MinMaxZoom = 4.0;

    // Margin around the explored land when the overlay opens: this share of its extent, at least this many tiles.
    private const double FitMarginShare = 0.06;
    private const double FitMarginTiles = 3.0;

    public static WorldMapLayout Create(Rect viewport, int mapWidth, int mapHeight)
    {
        return new WorldMapLayout(viewport, Math.Max(1, mapWidth), Math.Max(1, mapHeight), MinZoom, GetMapCenter(mapWidth, mapHeight));
    }

    // Gallean Upgrade, phase 2: the overlay opens fitted to the explored land (plus a margin) instead of the whole
    // map, so a 1024 map early in the game isn't a tiny patch. Everything explored (or no fog) gives the whole map.
    public static WorldMapLayout CreateFitted(Rect viewport, int mapWidth, int mapHeight, ImmutableBitmap? explored)
    {
        WorldMapLayout whole = Create(viewport, mapWidth, mapHeight);

        if (GetExploredBounds(explored) is not { } bounds)
        {
            return whole;
        }

        // A tile reaches one step past its centre in both diagonals; the margin adds a bit of land around it.
        double minDifference = bounds.MinDifference - 1;
        double maxDifference = bounds.MaxDifference + 1;
        double minSum = bounds.MinSum - 1;
        double maxSum = bounds.MaxSum + 1;
        double differenceMargin = Math.Max(FitMarginTiles, (maxDifference - minDifference) * FitMarginShare);
        double sumMargin = Math.Max(FitMarginTiles, (maxSum - minSum) * FitMarginShare);
        minDifference -= differenceMargin;
        maxDifference += differenceMargin;
        minSum -= sumMargin;
        maxSum += sumMargin;

        MinimapLayout fit = whole.Fit;
        double zoom = Math.Min(
            viewport.Width / Math.Max(1e-6, (maxDifference - minDifference) * fit.HalfWidth),
            viewport.Height / Math.Max(1e-6, (maxSum - minSum) * fit.HalfHeight));
        zoom = Math.Min(zoom, whole.MaxZoom);

        if (zoom <= MinZoom)
        {
            return whole;
        }

        double difference = (minDifference + maxDifference) / 2.0;
        double sum = (minSum + maxSum) / 2.0;

        return Clamp(whole with { Zoom = zoom, CenterCell = new Point((sum + difference) / 2.0, (sum - difference) / 2.0) });
    }

    // The explored tiles' extent along the map's two diagonals (x - y across the screen, x + y down it), or null with
    // no fog or nothing explored.
    internal static ExploredBounds? GetExploredBounds(ImmutableBitmap? explored)
    {
        if (explored is null)
        {
            return null;
        }

        int width = explored.Width;
        int minDifference = int.MaxValue, maxDifference = int.MinValue, minSum = int.MaxValue, maxSum = int.MinValue;
        ReadOnlySpan<ulong> words = explored.GetWords();

        for (int wordIndex = 0; wordIndex < words.Length; wordIndex++)
        {
            ulong word = words[wordIndex];

            while (word != 0)
            {
                int bit = System.Numerics.BitOperations.TrailingZeroCount(word);
                word &= word - 1;
                int index = (wordIndex << 6) + bit;
                int x = index % width;
                int y = index / width;
                minDifference = Math.Min(minDifference, x - y);
                maxDifference = Math.Max(maxDifference, x - y);
                minSum = Math.Min(minSum, x + y);
                maxSum = Math.Max(maxSum, x + y);
            }
        }

        return minSum == int.MaxValue ? null : new ExploredBounds(minDifference, maxDifference, minSum, maxSum);
    }

    // Centres the map on the cell, zooming in to at least the given zoom (at zoom 1 the map can't move).
    public WorldMapLayout CenterOn(WorldPosition cell, double minimumZoom)
    {
        double zoom = Math.Clamp(Math.Max(Zoom, minimumZoom), MinZoom, MaxZoom);

        return Clamp(this with { Zoom = zoom, CenterCell = new Point(cell.X, cell.Y) });
    }

    public double MaxZoom
    {
        get
        {
            double fitHalfWidth = Fit.HalfWidth;

            return fitHalfWidth > 0 ? Math.Max(MinMaxZoom, MaxTileHalfWidth / fitHalfWidth) : MinMaxZoom;
        }
    }

    // The whole-map layout at zoom 1.
    public MinimapLayout Fit => MinimapLayout.Create(MapWidth, MapHeight, GetFitBox(Viewport));

    // The layout at the current zoom and pan, in the minimap's terms (Box = where the whole map image goes).
    public MinimapLayout Current
    {
        get
        {
            MinimapLayout fit = Fit;
            double halfWidth = fit.HalfWidth * Zoom;
            double halfHeight = fit.HalfHeight * Zoom;
            Point center = Viewport.Center;
            double centerX = center.X - (CenterCell.X - CenterCell.Y) * halfWidth;
            double top = center.Y - (CenterCell.X + CenterCell.Y) * halfHeight;
            Point mapCenter = GetMapCenter(MapWidth, MapHeight);
            double boxWidth = fit.Box.Width * Zoom;
            double boxHeight = fit.Box.Height * Zoom;
            double boxCenterX = centerX + (mapCenter.X - mapCenter.Y) * halfWidth;
            double boxCenterY = top + (mapCenter.X + mapCenter.Y) * halfHeight;
            Rect box = new(boxCenterX - boxWidth / 2.0, boxCenterY - boxHeight / 2.0, boxWidth, boxHeight);

            return new MinimapLayout(box, MapWidth, MapHeight, centerX, top, halfWidth, halfHeight);
        }
    }

    public Point CellToScreen(double cellX, double cellY)
    {
        return Current.CellToScreen(cellX, cellY);
    }

    // The tile under the point, or null outside the map.
    public WorldPosition? ToCell(Point point)
    {
        MinimapLayout layout = Current;
        WorldPosition cell = layout.ToCell(point);

        return cell.X >= 0 && cell.X < MapWidth && cell.Y >= 0 && cell.Y < MapHeight ? cell : null;
    }

    public Point ToFractionalCell(Point point)
    {
        MinimapLayout layout = Current;
        double diagonalX = (point.X - layout.CenterX) / layout.HalfWidth;
        double diagonalY = (point.Y - layout.Top) / layout.HalfHeight;

        return new Point((diagonalX + diagonalY) / 2.0, (diagonalY - diagonalX) / 2.0);
    }

    public WorldMapLayout WithViewport(Rect viewport)
    {
        return this with { Viewport = viewport };
    }

    // Zooms by the factor while the point stays over the same spot of the map.
    public WorldMapLayout ZoomAt(Point anchor, double factor)
    {
        double zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);

        if (zoom == Zoom)
        {
            return this;
        }

        Point anchorCell = ToFractionalCell(anchor);
        MinimapLayout fit = Fit;
        double halfWidth = fit.HalfWidth * zoom;
        double halfHeight = fit.HalfHeight * zoom;
        Vector offset = anchor - Viewport.Center;
        double difference = (anchorCell.X - anchorCell.Y) - offset.X / halfWidth;
        double sum = (anchorCell.X + anchorCell.Y) - offset.Y / halfHeight;

        return Clamp(this with { Zoom = zoom, CenterCell = new Point((sum + difference) / 2.0, (sum - difference) / 2.0) });
    }

    // Screen pixels per second the map moves while W/A/S/D or an arrow key is held.
    public const double KeyPanSpeed = 900.0;

    // Moves the view the way the keys point (left = see more of the left side), like W/A/S/D on the world view.
    public WorldMapLayout PanByKeys(Vector direction, double seconds)
    {
        if (direction is { X: 0, Y: 0 } || seconds <= 0)
        {
            return this;
        }

        return PanBy(-direction.Normalize() * (KeyPanSpeed * seconds));
    }

    // Moves the map with the mouse: the spot under the pointer follows a drag of this many pixels.
    public WorldMapLayout PanBy(Vector delta)
    {
        MinimapLayout layout = Current;
        double difference = (CenterCell.X - CenterCell.Y) - delta.X / layout.HalfWidth;
        double sum = (CenterCell.X + CenterCell.Y) - delta.Y / layout.HalfHeight;

        return Clamp(this with { CenterCell = new Point((sum + difference) / 2.0, (sum - difference) / 2.0) });
    }

    private static WorldMapLayout Clamp(WorldMapLayout layout)
    {
        // At zoom 1 the map stays centred; zoomed in, the centre may go anywhere on the map.
        if (layout.Zoom <= MinZoom)
        {
            return layout with { CenterCell = GetMapCenter(layout.MapWidth, layout.MapHeight) };
        }

        return layout with
        {
            CenterCell = new Point(
                Math.Clamp(layout.CenterCell.X, 0, layout.MapWidth - 1),
                Math.Clamp(layout.CenterCell.Y, 0, layout.MapHeight - 1))
        };
    }

    private static Point GetMapCenter(int mapWidth, int mapHeight)
    {
        return new Point((Math.Max(1, mapWidth) - 1) / 2.0, (Math.Max(1, mapHeight) - 1) / 2.0);
    }

    // The largest 2:1 box centred in the viewport: the map images are drawn at the isometric 2:1 ratio.
    private static Rect GetFitBox(Rect viewport)
    {
        double width = Math.Min(viewport.Width, viewport.Height * 2.0);
        double height = width / 2.0;

        return new Rect(viewport.Center.X - width / 2.0, viewport.Center.Y - height / 2.0, Math.Max(width, 1), Math.Max(height, 0.5));
    }
}

internal readonly record struct ExploredBounds(int MinDifference, int MaxDifference, int MinSum, int MaxSum);
