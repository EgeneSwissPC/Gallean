using System.Diagnostics;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;

namespace Gallean.Client;

// Gallean Upgrade: the map inside the world map overlay (docs/world-map-overlay.md). Draws a minimap-style image
// (terrain, visible objects, hidden tiles black) built at the overlay's size while it is open, the minimap's markers
// on top as vectors and the camera rectangle. Wheel zooms at the pointer, right-drag pans, a left click closes the
// overlay and moves the camera to that tile. Until the big image is ready the minimap's image is drawn instead.
internal sealed class WorldMapVisual : AbstractAnimatedVisual
{
    public const double MarkerScale = 1.5;

    // The detail picture is drawn once the tiles on screen are this much bigger than in the big image, and the zoom
    // and pan have been still this long.
    private const double DetailThreshold = 1.3;
    private static readonly TimeSpan DetailDelay = TimeSpan.FromMilliseconds(150);

    private WorldCamera? camera;
    private WorldScreenSnapshotWorker? snapshotWorker;
    private WorldMapLayout? layout;
    private Point? panAnchor;
    private bool wasOpen;
    private bool redrawRequested = true;
    private Point lastCameraCenter;
    private double lastCameraZoom = double.NaN;
    private WorldRenderState? lastWorldState;
    private SKImage? image;
    private MinimapLayout imageLayout;
    private WorldRenderState? requestedState;
    private Task? buildTask;
    private int generation;
    private SKImage? detail;
    private MinimapLayout detailLayout;
    private (object, object, object)? detailKey;
    private Task? detailTask;
    private long lastLayoutChange;

    public WorldMapVisual()
    {
        ClipToBounds = true;
        Focusable = false;
    }

    private WorldScreenViewModel? ViewModel => DataContext as WorldScreenViewModel;

    // For tests: the layout in use and whether the overlay's own image is ready.
    internal WorldMapLayout? Layout => layout;

    internal bool HasWorldMapImage => image is not null;

    internal Task? BuildTask => buildTask;

    // For tests: a screen-resolution picture of the zoomed-in part is ready for the current zoom and pan.
    internal bool HasCurrentDetail => detail is not null && layout is { } current && detailLayout == current.Current;

    public void Attach(WorldCamera worldCamera, WorldScreenSnapshotWorker worker)
    {
        camera = worldCamera;
        snapshotWorker = worker;
        redrawRequested = true;
    }

    // The tile a point of this control shows (null outside the map), for tests and clicks.
    internal WorldPosition? GetCellAt(Point point)
    {
        return layout?.ToCell(point);
    }

    internal void ZoomAt(Point point, double factor)
    {
        if (layout is { } current)
        {
            layout = current.ZoomAt(point, factor);
            lastLayoutChange = Stopwatch.GetTimestamp();
            redrawRequested = true;
        }
    }

    internal void PanBy(Vector delta)
    {
        if (layout is { } current)
        {
            layout = current.PanBy(delta);
            lastLayoutChange = Stopwatch.GetTimestamp();
            redrawRequested = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (e.Delta.Y != 0)
        {
            ZoomAt(e.GetPosition(this), e.Delta.Y > 0 ? WorldMapLayout.ZoomStepFactor : 1.0 / WorldMapLayout.ZoomStepFactor);
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        PointerPoint point = e.GetCurrentPoint(this);

        if (point.Properties.IsRightButtonPressed)
        {
            panAnchor = point.Position;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
        else if (point.Properties.IsLeftButtonPressed)
        {
            e.Handled = true;

            if (ViewModel is { } viewModel && layout is { } current)
            {
                viewModel.JumpFromWorldMap(ClampToMap(current, point.Position));
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (panAnchor is { } anchor)
        {
            Point position = e.GetPosition(this);
            PanBy(position - anchor);
            panAnchor = position;
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (panAnchor is not null && e.InitialPressMouseButton == MouseButton.Right)
        {
            panAnchor = null;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);

        panAnchor = null;
    }

    protected override void OnSizeChanged(Avalonia.Controls.SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);

        if (layout is { } current)
        {
            layout = current.WithViewport(new Rect(e.NewSize));
        }

        redrawRequested = true;
    }

    // Outside the diamond a click lands on the nearest tile of the map's edge, like the minimap.
    private static WorldPosition ClampToMap(WorldMapLayout layout, Point point)
    {
        Point cell = layout.ToFractionalCell(point);

        return new WorldPosition(
            Math.Clamp((int)Math.Round(cell.X), 0, layout.MapWidth - 1),
            Math.Clamp((int)Math.Round(cell.Y), 0, layout.MapHeight - 1));
    }

    protected override void OnFrame(TimeSpan frameTime)
    {
        bool isOpen = ViewModel?.IsWorldMapOpen == true;

        if (isOpen != wasOpen)
        {
            wasOpen = isOpen;

            if (isOpen)
            {
                // Every opening starts with the whole map.
                layout = null;
                redrawRequested = true;
            }
            else
            {
                Release();
            }
        }

        if (!isOpen || snapshotWorker is null)
        {
            return;
        }

        WorldScreenSnapshot? snapshot = snapshotWorker.Current;

        if (snapshot is null)
        {
            return;
        }

        WorldMap map = snapshot.WorldState.Terrain.Map;

        if (layout is not { } current || current.MapWidth != map.Width || current.MapHeight != map.Height)
        {
            layout = WorldMapLayout.Create(new Rect(Bounds.Size), map.Width, map.Height);
            redrawRequested = true;
        }

        RequestImage(snapshot.WorldState);
        RequestDetail(snapshot.WorldState);

        bool redraw = redrawRequested;

        if (camera is not null && (camera.Center != lastCameraCenter || camera.Zoom != lastCameraZoom))
        {
            redraw = true;
        }

        if (!ReferenceEquals(snapshot.WorldState, lastWorldState))
        {
            redraw = true;
        }

        if (redraw)
        {
            redrawRequested = false;

            if (camera is not null)
            {
                lastCameraCenter = camera.Center;
                lastCameraZoom = camera.Zoom;
            }

            lastWorldState = snapshot.WorldState;
            InvalidateVisual();
        }
    }

    // Builds the overlay image for the snapshot's state, one build at a time. Stack moves cost nothing (the image parts
    // are keyed on the terrain, the object fog and the hidden tiles); a build that finds a newer snapshot returns null
    // and the next frame asks again.
    private void RequestImage(WorldRenderState state)
    {
        if (snapshotWorker is null || buildTask is not null || ReferenceEquals(state, requestedState))
        {
            return;
        }

        requestedState = state;
        int buildGeneration = generation;
        WorldMap map = state.Terrain.Map;
        buildTask = BuildAsync(snapshotWorker, state, map, buildGeneration);
    }

    private async Task BuildAsync(WorldScreenSnapshotWorker worker, WorldRenderState state, WorldMap map, int buildGeneration)
    {
        SKImage? built;

        try
        {
            built = await worker.BuildWorldMapImageAsync(state);
        }
        catch (Exception exception)
        {
            built = null;
            ViewModel?.GameModel.Log.Error("Failed to build the world map image.", exception);
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            buildTask = null;

            if (buildGeneration != generation)
            {
                return;
            }

            if (built is null)
            {
                // A newer snapshot replaced the caches: try again with it.
                requestedState = null;
                return;
            }

            image = built;
            imageLayout = WorldRenderContentProvider.GetNativeLayout(map.Width, map.Height, WorldRenderContentProvider.GetWorldMapNativeWidth(map.Width, map.Height));
            redrawRequested = true;
        });
    }

    // Zoomed in past the big image's resolution (a 1024 map's image has ~2 px per half tile), the visible part is drawn
    // again at screen resolution once the zoom and pan have rested for a moment. Keyed on what the picture shows
    // (terrain, object fog, hidden tiles), so armies moving during other turns don't redraw it.
    private void RequestDetail(WorldRenderState state)
    {
        if (snapshotWorker is null || detailTask is not null || layout is not { } current)
        {
            return;
        }

        MinimapLayout wanted = current.Current;
        double imageHalfWidth = WorldRenderContentProvider.GetNativeLayout(current.MapWidth, current.MapHeight, WorldRenderContentProvider.GetWorldMapNativeWidth(current.MapWidth, current.MapHeight)).HalfWidth;

        if (wanted.HalfWidth <= imageHalfWidth * DetailThreshold)
        {
            return;
        }

        (object, object, object) key = (state.Terrain, state.ObjectFog, state.Minimap.HiddenPositions);

        if (detail is not null && detailLayout == wanted && Equals(detailKey, key))
        {
            return;
        }

        if (Stopwatch.GetElapsedTime(lastLayoutChange) < DetailDelay)
        {
            return;
        }

        int width = (int)Math.Ceiling(Bounds.Width);
        int height = (int)Math.Ceiling(Bounds.Height);
        int buildGeneration = generation;
        detailTask = BuildDetailAsync(snapshotWorker, state, wanted, key, width, height, buildGeneration);
    }

    private async Task BuildDetailAsync(WorldScreenSnapshotWorker worker, WorldRenderState state, MinimapLayout wanted, (object, object, object) key, int width, int height, int buildGeneration)
    {
        SKImage? built;

        try
        {
            built = await worker.BuildWorldMapDetailImageAsync(state, wanted, width, height);
        }
        catch (Exception exception)
        {
            built = null;
            ViewModel?.GameModel.Log.Error("Failed to build the world map detail.", exception);
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            detailTask = null;

            if (buildGeneration != generation || built is null)
            {
                return;
            }

            detail = built;
            detailLayout = wanted;
            detailKey = key;
            redrawRequested = true;
        });
    }

    private void Release()
    {
        generation++;
        image = null;
        detail = null;
        detailKey = null;
        requestedState = null;
        panAnchor = null;
        snapshotWorker?.ReleaseWorldMap();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (snapshotWorker is null || layout is not { } current || ViewModel?.IsWorldMapOpen != true)
        {
            return;
        }

        WorldScreenSnapshot? snapshot = snapshotWorker.AcquireCurrent(out IDisposable? contentLease);

        if (snapshot is null)
        {
            return;
        }

        WorldMap map = snapshot.WorldState.Terrain.Map;
        SKImage drawnImage;
        MinimapLayout drawnLayout;

        if (image is not null && current.MapWidth == map.Width && current.MapHeight == map.Height)
        {
            drawnImage = image;
            drawnLayout = imageLayout;
        }
        else
        {
            drawnImage = snapshot.WorldContent.MinimapImage;
            drawnLayout = WorldRenderContentProvider.GetNativeLayout(map.Width, map.Height, WorldRenderContentProvider.GetMinimapNativeWidth(map.Width, map.Height));
        }

        IReadOnlyList<Point> viewportCells = MinimapVisual.ComputeViewportCells(camera);

        context.Custom(new WorldMapRenderOperation(new Rect(Bounds.Size), drawnImage, drawnLayout, snapshot.WorldState.Minimap, current.Current, viewportCells, contentLease)
        {
            Detail = detail,
            DetailLayout = detailLayout
        });
    }
}
