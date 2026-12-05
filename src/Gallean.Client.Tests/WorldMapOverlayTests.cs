using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Gallean.Common;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade: world map overlay (docs/world-map-overlay.md).
public sealed class WorldMapOverlayTests
{
    private static readonly Rect Viewport = new(0, 0, 1290, 700);

    [TestCase(48, 48)]
    [TestCase(1024, 1024)]
    [TestCase(30, 70)]
    public void FitShowsWholeMapTest(int width, int height)
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, width, height);

        Assert.That(layout.Zoom, Is.EqualTo(1.0));

        // The four corners of the diamond lie inside the viewport, and the map's middle sits in its middle.
        foreach ((double x, double y) in new[] { (-0.5, -0.5), (width - 0.5, -0.5), (width - 0.5, height - 0.5), (-0.5, height - 0.5) })
        {
            Point corner = layout.CellToScreen(x, y);
            Assert.That(Viewport.Inflate(0.001).Contains(corner), Is.True, $"corner {x},{y} at {corner}");
        }

        Point middle = layout.CellToScreen((width - 1) / 2.0, (height - 1) / 2.0);
        Assert.That(middle.X, Is.EqualTo(Viewport.Center.X).Within(1e-6));
        Assert.That(middle.Y, Is.EqualTo(Viewport.Center.Y).Within(1e-6));

        // The diamond fills the 2:1 box: left and right corners touch its sides within a tile.
        double tileWidth = layout.Current.HalfWidth * 2;
        double left = layout.CellToScreen(-0.5, height - 0.5).X;
        double right = layout.CellToScreen(width - 0.5, -0.5).X;
        Assert.That(right - left, Is.EqualTo(Viewport.Width).Within(tileWidth * 2));
    }

    [Test]
    public void ToCellRoundTripsAtEveryZoomTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 64, 48);
        WorldMapLayout[] layouts =
        [
            layout,
            layout.ZoomAt(new Point(300, 200), 3.0),
            layout.ZoomAt(new Point(900, 500), 2.0).PanBy(new Vector(-150, 80)),
            layout.ZoomAt(Viewport.Center, 100.0)
        ];

        foreach (WorldMapLayout current in layouts)
        {
            for (int y = 0; y < 48; y += 3)
            {
                for (int x = 0; x < 64; x += 3)
                {
                    Point center = current.CellToScreen(x, y);
                    Assert.That(current.ToCell(center), Is.EqualTo(new WorldPosition(x, y)), $"zoom {current.Zoom}");

                    // A point a third of a tile off the centre still picks the same tile.
                    Point nearby = center + new Vector(current.Current.HalfWidth / 3.0, current.Current.HalfHeight / 3.0);
                    Assert.That(current.ToCell(nearby), Is.EqualTo(new WorldPosition(x, y)));
                }
            }
        }
    }

    [Test]
    public void ClickOutsideMapPicksNothingTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 48, 48);

        Assert.That(layout.ToCell(new Point(5, 5)), Is.Null);
        Assert.That(layout.ToCell(layout.CellToScreen(-1, 10)), Is.Null);
        Assert.That(layout.ToCell(layout.CellToScreen(10, 48)), Is.Null);
    }

    [Test]
    public void ZoomKeepsSpotUnderPointerTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 1024, 1024);
        Point anchor = new(400, 250);
        WorldPosition? before = layout.ToCell(anchor);
        Point beforeCell = layout.ToFractionalCell(anchor);

        WorldMapLayout zoomed = layout.ZoomAt(anchor, WorldMapLayout.ZoomStepFactor).ZoomAt(anchor, WorldMapLayout.ZoomStepFactor);

        Assert.That(zoomed.Zoom, Is.EqualTo(WorldMapLayout.ZoomStepFactor * WorldMapLayout.ZoomStepFactor).Within(1e-9));
        Assert.That(zoomed.ToCell(anchor), Is.EqualTo(before));
        Assert.That(zoomed.ToFractionalCell(anchor).X, Is.EqualTo(beforeCell.X).Within(1e-6));
        Assert.That(zoomed.ToFractionalCell(anchor).Y, Is.EqualTo(beforeCell.Y).Within(1e-6));

        // Tiles get bigger by the zoom factor.
        Assert.That(zoomed.Current.HalfWidth, Is.EqualTo(layout.Current.HalfWidth * zoomed.Zoom).Within(1e-9));
    }

    [Test]
    public void ZoomIsClampedTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 1024, 1024);

        WorldMapLayout full = layout.ZoomAt(new Point(100, 100), 1e6);
        Assert.That(full.Zoom, Is.EqualTo(layout.MaxZoom));
        Assert.That(full.Current.HalfWidth, Is.EqualTo(14.0).Within(1e-9), "zoomed in fully a 1024 map shows 28 px tiles");

        // Zooming back out to 1 recentres the whole map, wherever it was panned to.
        WorldMapLayout back = full.PanBy(new Vector(500, 300)).ZoomAt(new Point(100, 100), 1e-6);
        Assert.That(back.Zoom, Is.EqualTo(WorldMapLayout.MinZoom));
        Assert.That(back, Is.EqualTo(layout));

        // A small map can still zoom 4x.
        Assert.That(WorldMapLayout.Create(Viewport, 48, 48).MaxZoom, Is.EqualTo(4.0));
    }

    [Test]
    public void PanMovesMapWithPointerTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 256, 256).ZoomAt(Viewport.Center, 4.0);
        Point start = new(600, 300);
        Point cell = layout.ToFractionalCell(start);
        Vector drag = new(-120, 45);

        WorldMapLayout panned = layout.PanBy(drag);

        Point moved = panned.ToFractionalCell(start + drag);
        Assert.That(moved.X, Is.EqualTo(cell.X).Within(1e-6));
        Assert.That(moved.Y, Is.EqualTo(cell.Y).Within(1e-6));

        // At zoom 1 there is nothing to pan: the whole map stays centred.
        WorldMapLayout fit = WorldMapLayout.Create(Viewport, 256, 256);
        Assert.That(fit.PanBy(drag), Is.EqualTo(fit));

        // The centre can't leave the map.
        WorldMapLayout far = layout.PanBy(new Vector(1e6, 1e6));
        Assert.That(far.CenterCell.X, Is.InRange(0, 255));
        Assert.That(far.CenterCell.Y, Is.InRange(0, 255));
    }

    [Test]
    public void KeysPanTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 256, 256).ZoomAt(Viewport.Center, 4.0);
        double step = WorldMapLayout.KeyPanSpeed * 0.5;

        // D held for half a second: the view moves right, so the spot that was right of the middle comes to the middle.
        Point right = layout.ToFractionalCell(Viewport.Center + new Vector(step, 0));
        Point middle = layout.PanByKeys(new Vector(1, 0), 0.5).ToFractionalCell(Viewport.Center);
        Assert.That(middle.X, Is.EqualTo(right.X).Within(1e-6));
        Assert.That(middle.Y, Is.EqualTo(right.Y).Within(1e-6));

        // W: the spot above comes down to the middle.
        Point above = layout.ToFractionalCell(Viewport.Center + new Vector(0, -step));
        Point middleUp = layout.PanByKeys(new Vector(0, -1), 0.5).ToFractionalCell(Viewport.Center);
        Assert.That(middleUp.X, Is.EqualTo(above.X).Within(1e-6));
        Assert.That(middleUp.Y, Is.EqualTo(above.Y).Within(1e-6));

        // Diagonals move at the same speed; no key or no time does nothing.
        Point diagonal = layout.PanByKeys(new Vector(1, 1), 0.5).ToFractionalCell(Viewport.Center);
        Point expected = layout.ToFractionalCell(Viewport.Center + new Vector(step, step) / Math.Sqrt(2));
        Assert.That(diagonal.X, Is.EqualTo(expected.X).Within(1e-6));
        Assert.That(diagonal.Y, Is.EqualTo(expected.Y).Within(1e-6));
        Assert.That(layout.PanByKeys(default, 0.5), Is.EqualTo(layout));
        Assert.That(layout.PanByKeys(new Vector(1, 0), 0), Is.EqualTo(layout));
    }

    [Test]
    public void ViewportChangeKeepsCentreTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 128, 128).ZoomAt(new Point(200, 200), 3.0);
        WorldMapLayout resized = layout.WithViewport(new Rect(0, 0, 900, 500));

        Assert.That(resized.ToFractionalCell(resized.Viewport.Center).X, Is.EqualTo(layout.CenterCell.X).Within(1e-6));
        Assert.That(resized.ToFractionalCell(resized.Viewport.Center).Y, Is.EqualTo(layout.CenterCell.Y).Within(1e-6));
    }

    [Test]
    public async Task HotkeysTest()
    {
        (WorldScreenViewModel world, GameViewModel game) = CreateWorld();

        Assert.That(Hotkey(world, Key.M), Is.EqualTo(new IRelayCommand[] { world.ToggleWorldMapCommand }));
        Assert.That(Hotkey(world, Key.G), Is.EqualTo(new IRelayCommand[] { world.ContinuePathCommand }));

        // M opens, M closes.
        Press(world, Key.M);
        Assert.That(world.IsWorldMapOpen, Is.True);

        // While the map is open the other world keys do nothing (it covers the army bar and the buttons).
        Assert.That(Hotkey(world, Key.E), Is.Empty);
        Assert.That(Hotkey(world, Key.Tab), Is.Empty);
        Assert.That(Hotkey(world, Key.G), Is.Empty);

        Press(world, Key.M);
        Assert.That(world.IsWorldMapOpen, Is.False);

        // Esc closes the map and nothing else: no game menu, the selection stays.
        await world.HandleMapClickAsync(new WorldPosition(0, 0), null, 1);
        Press(world, Key.M);
        world.CloseCommand.Execute(null);

        Assert.That(world.IsWorldMapOpen, Is.False);
        Assert.That(game.TopScreen, Is.SameAs(world));
        Assert.That(world.StackItems.Single().IsSelected, Is.True);

        // Without the map, Esc works as before (deselects the army).
        world.CloseCommand.Execute(null);
        Assert.That(world.StackItems.Single().IsSelected, Is.False);
    }

    [Test]
    public async Task ContinuePathOnGAndMapOpensWhileBusyTest()
    {
        (WorldScreenViewModel world, _) = CreateWorld();

        await world.HandleMapClickAsync(new WorldPosition(0, 0), null, 1);
        await world.HandleMapClickAsync(new WorldPosition(3, 0), null, 1);

        Assert.That(world.ContinuePathCommand.CanExecute(null), Is.True);

        // G walks the stored path.
        Press(world, Key.G);

        // The army is walking: the screen is busy, but the map still opens (it opens at any time).
        Assert.That(world.ContinuePathCommand.CanExecute(null), Is.False);
        Press(world, Key.M);
        Assert.That(world.IsWorldMapOpen, Is.True);

        world.CompleteAnimation();
        world.CompleteAnimation();
        world.CompleteAnimation();

        Assert.That(world.GameModel.Snapshot.WorldState.Stacks[new WorldStackId("Stack1")].Position, Is.EqualTo(new WorldPosition(3, 0)));
        Assert.That(world.IsWorldMapOpen, Is.True, "the walk doesn't close the map");
    }

    [Test]
    public void ClickOnMapMovesCameraTest()
    {
        (WorldScreenViewModel world, _) = CreateWorld();
        List<WorldPosition> focused = [];
        world.CameraFocusRequested += (position, _) => focused.Add(position);

        world.ToggleWorldMapCommand.Execute(null);
        world.JumpFromWorldMap(new WorldPosition(2, 0));

        Assert.That(world.IsWorldMapOpen, Is.False);
        Assert.That(world.CameraFocus, Is.EqualTo(new WorldPosition(2, 0)));
        Assert.That(focused, Is.EqualTo(new[] { new WorldPosition(2, 0) }));
    }

    // Phase 2: the overlay opens fitted to the explored land plus a small margin.
    [Test]
    public void FitToExploredLandTest()
    {
        ImmutableBitmap explored = Disc(1024, 1024, new WorldPosition(150, 150), 40);
        WorldMapLayout layout = WorldMapLayout.CreateFitted(Viewport, 1024, 1024, explored);

        Assert.That(layout.Zoom, Is.GreaterThan(5.0), "a small explored patch is zoomed in");

        double left = double.MaxValue, right = double.MinValue, top = double.MaxValue, bottom = double.MinValue;

        for (int y = 0; y < 1024; y++)
        {
            for (int x = 0; x < 1024; x++)
            {
                if (!explored.Get(x, y))
                {
                    continue;
                }

                // Every corner of every explored tile is on screen.
                foreach ((double cx, double cy) in new[] { (x - 0.5, y - 0.5), (x + 0.5, y - 0.5), (x + 0.5, y + 0.5), (x - 0.5, y + 0.5) })
                {
                    Point corner = layout.CellToScreen(cx, cy);
                    Assert.That(Viewport.Contains(corner), Is.True, $"tile {x},{y} corner at {corner}");
                    left = Math.Min(left, corner.X);
                    right = Math.Max(right, corner.X);
                    top = Math.Min(top, corner.Y);
                    bottom = Math.Max(bottom, corner.Y);
                }
            }
        }

        // Only a small margin: the explored land fills most of the width or the height, centred.
        Assert.That(Math.Max((right - left) / Viewport.Width, (bottom - top) / Viewport.Height), Is.GreaterThan(0.75));
        Assert.That((left + right) / 2.0, Is.EqualTo(Viewport.Center.X).Within(2.0));
        Assert.That((top + bottom) / 2.0, Is.EqualTo(Viewport.Center.Y).Within(2.0));

        // Zooming out still reaches the whole map.
        WorldMapLayout zoomedOut = layout.ZoomAt(Viewport.Center, 1e-9);
        Assert.That(zoomedOut.Zoom, Is.EqualTo(WorldMapLayout.MinZoom));
        Assert.That(zoomedOut.CenterCell, Is.EqualTo(WorldMapLayout.Create(Viewport, 1024, 1024).CenterCell));
    }

    [TestCase("all")]
    [TestCase("none")]
    [TestCase("no fog")]
    [TestCase("corners")]
    public void FitShowsWholeMapWhenEverythingIsExploredTest(string explored)
    {
        ImmutableBitmap? bitmap = explored switch
        {
            "all" => ImmutableBitmap.Create(64, 48, initialValue: true),
            "none" => ImmutableBitmap.Create(64, 48),
            "corners" => Corners(64, 48),
            _ => null
        };

        WorldMapLayout layout = WorldMapLayout.CreateFitted(Viewport, 64, 48, bitmap);

        Assert.That(layout, Is.EqualTo(WorldMapLayout.Create(Viewport, 64, 48)));
    }

    // Phase 2: the hover label picks the marker under the pointer.
    [Test]
    public void HoverHitTestTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 48, 48).ZoomAt(Viewport.Center, 4.0);
        MinimapState.Marker city = new(new WorldPosition(20, 20), Colors.Red, MinimapState.MarkerType.City);
        MinimapState.Marker armyInCity = new(new WorldPosition(20, 20), Colors.Red, MinimapState.MarkerType.Stack);
        MinimapState.Marker ruin = new(new WorldPosition(26, 20), Colors.Gray, MinimapState.MarkerType.Ruin);
        MinimapState.Marker army = new(new WorldPosition(24, 26), Colors.Blue, MinimapState.MarkerType.Stack);
        MinimapState.Marker[] markers = [armyInCity, city, ruin, army];
        MinimapLayout current = layout.Current;

        // Right on a marker; an army inside a city names the city.
        Assert.That(WorldMapHover.HitTest(markers, current, current.CellToScreen(26, 20), WorldMapVisual.MarkerScale), Is.SameAs(ruin));
        Assert.That(WorldMapHover.HitTest(markers, current, current.CellToScreen(20, 20), WorldMapVisual.MarkerScale), Is.SameAs(city));

        // A few pixels off still counts; the nearer of two wins.
        Point nearArmy = current.CellToScreen(24, 26) + new Vector(3, -2);
        Assert.That(WorldMapHover.HitTest(markers, current, nearArmy, WorldMapVisual.MarkerScale), Is.SameAs(army));

        // Empty land between them: nothing.
        Assert.That(WorldMapHover.HitTest(markers, current, current.CellToScreen(23, 21), WorldMapVisual.MarkerScale), Is.Null);
        Assert.That(WorldMapHover.HitTest([], current, Viewport.Center, WorldMapVisual.MarkerScale), Is.Null);

        // Zoomed out, markers are bigger than their tiles: a point at the edge of the drawn capital still names it.
        WorldMapLayout whole = WorldMapLayout.Create(Viewport, 1024, 1024);
        MinimapState.Marker capital = new(new WorldPosition(500, 500), Colors.Red, MinimapState.MarkerType.Capital);
        Point edge = whole.Current.CellToScreen(500, 500) + new Vector(8.0 * WorldMapVisual.MarkerScale, 0);
        Assert.That(WorldMapHover.HitTest([capital], whole.Current, edge, WorldMapVisual.MarkerScale), Is.SameAs(capital));
    }

    [Test]
    public void HoverLabelSitsUnderThePointerInsideTheMapTest()
    {
        Size area = new(1000, 700);
        Size label = new(200, 30);

        Assert.That(WorldMapHoverPanel.GetLabelPosition(new Point(500, 300), label, area), Is.EqualTo(new Point(400, 300 + WorldMapHoverPanel.Gap)));
        Assert.That(WorldMapHoverPanel.GetLabelPosition(new Point(20, 300), label, area).X, Is.Zero);
        Assert.That(WorldMapHoverPanel.GetLabelPosition(new Point(990, 300), label, area).X, Is.EqualTo(800));
        Assert.That(WorldMapHoverPanel.GetLabelPosition(new Point(500, 690), label, area).Y, Is.EqualTo(690 - WorldMapHoverPanel.Gap - 30));
    }

    [Test]
    public void HoverLabelTextTest()
    {
        (WorldScreenViewModel world, _) = CreateWorld(withEnemy: true);
        WorldState state = world.GameModel.Snapshot.WorldState;
        string leaderName = UnitNameResolver.Resolve(state.Stacks[new WorldStackId("Stack1")].GetLeader(world.GameModel.Definitions).Unit, world.GameModel.Definitions, world.GameModel.Texts);
        string enemyRace = WorldPlayerFormatter.FormatRaceName(world.GameModel.Definitions, world.GameModel.Texts, state.Players[new WorldPlayerId(2)]);

        Assert.That(world.DescribeWorldMapMarker(new MinimapState.Marker(new WorldPosition(0, 0), Colors.Red, MinimapState.MarkerType.Stack)),
            Is.EqualTo(Tr("{0} – your army", leaderName)));
        Assert.That(world.DescribeWorldMapMarker(new MinimapState.Marker(new WorldPosition(3, 0), Colors.Red, MinimapState.MarkerType.Stack)),
            Is.EqualTo(Tr("Army – {0}", enemyRace)));

        // A marker from an older snapshot whose army has gone: no label.
        Assert.That(world.DescribeWorldMapMarker(new MinimapState.Marker(new WorldPosition(2, 0), Colors.Red, MinimapState.MarkerType.Stack)), Is.Null);
    }

    // Phase 2: the ownership layer follows the engine's land owner and leaves unexplored tiles empty.
    [Test]
    public void OwnershipTintDataTest()
    {
        WorldMap map = TestHelpers.BuildMap(
        [
            "HHH..UU",
            "HH...UU",
            "H~~..UU",
            "....EEE"
        ]);
        WorldPlayer human = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Human, map);
        WorldPlayer undead = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Undead, map);
        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(human.LordId, human.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(undead.LordId, undead.Race, LordCategory.Warrior))
            .WithPlayer(human)
            .WithPlayer(undead)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .BuildSession();
        WorldState state = session.World.State;

        // Explored: everything but the last column.
        ImmutableBitmap.Builder builder = ImmutableBitmap.Create(7, 4).ToBuilder();

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                builder.Set(x, y);
            }
        }

        ImmutableBitmap explored = builder.ToImmutable();
        WorldMapOwnership ownership = WorldMapOwnership.Build(state, explored);
        WorldPlan plan = WorldPlan.For(state);

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 7; x++)
            {
                WorldPlayerId? expected = explored.Get(x, y) ? plan.GetLandOwner(new WorldPosition(x, y)) : null;
                Assert.That(ownership.GetOwner(x, y), Is.EqualTo(expected), $"tile {x},{y}");
            }
        }

        Assert.That(ownership.GetOwner(0, 0), Is.EqualTo(human.Id));
        Assert.That(ownership.GetOwner(5, 0), Is.EqualTo(undead.Id));
        Assert.That(ownership.GetOwner(6, 0), Is.Null, "unexplored undead land");
        Assert.That(ownership.GetOwner(4, 3), Is.Null, "elven land with no elven player");
        Assert.That(ownership.GetOwner(1, 2), Is.Null, "water");

        // No fog: every tile counts; the image has the owner's colour where owned and nothing elsewhere.
        WorldMapOwnership all = WorldMapOwnership.Build(state, null);
        Assert.That(all.GetOwner(6, 0), Is.EqualTo(undead.Id));

        using SkiaSharp.SKImage image = all.ToImage(state);
        using SkiaSharp.SKBitmap pixels = SkiaSharp.SKBitmap.FromImage(image);
        Avalonia.Media.Color humanColor = WorldMapOwnership.GetRaceColor(WorldRace.Human);
        SkiaSharp.SKColor owned = pixels.GetPixel(0, 0);
        Assert.That((owned.Red, owned.Green, owned.Blue, owned.Alpha), Is.EqualTo((humanColor.R, humanColor.G, humanColor.B, WorldMapOwnership.TintAlpha)));
        Assert.That(pixels.GetPixel(3, 0).Alpha, Is.Zero);
    }

    // Phase 2: the army list rows and what a click on one does.
    [Test]
    public void ArmyRowsTest()
    {
        (WorldScreenViewModel world, _) = CreateWorld();
        List<WorldPosition> focused = [];
        world.CameraFocusRequested += (position, _) => focused.Add(position);

        Assert.That(world.WorldMapArmies, Is.Empty, "built only while the map is open");

        world.ToggleWorldMapCommand.Execute(null);
        WorldMapArmyRowViewModel row = world.WorldMapArmies.Single();

        // The leader alone: 1 of leadership 6, 1 of 1 alive, no items.
        Assert.That(row.StackId, Is.EqualTo(new WorldStackId("Stack1")));
        Assert.That((row.LeadershipText, row.UnitsText, row.HasItems, row.HasDeadUnits), Is.EqualTo(("1/6", "1/1", false, false)));
        Assert.That(row.ItemValue.Resources, Is.EqualTo(WorldResourceSet.Empty));

        // A click centres the map on the army and moves the camera; the map stays open.
        world.FocusWorldMapArmyCommand.Execute(row.StackId);
        Assert.That(world.IsWorldMapOpen, Is.True);
        Assert.That(world.FocusedWorldMapArmy, Is.EqualTo(row.StackId));
        Assert.That(world.WorldMapArmies.Single().IsFocused, Is.True);
        Assert.That(focused, Is.EqualTo(new[] { new WorldPosition(0, 0) }));
        Assert.That(world.TakeWorldMapFocus(), Is.EqualTo(new WorldPosition(0, 0)));
        Assert.That(world.TakeWorldMapFocus(), Is.Null);

        // O switches the ownership layer only while the map is open; outside, O is still "next army with an order".
        Press(world, Key.O);
        Assert.That(world.IsOwnershipLayerOn, Is.True);
        Press(world, Key.O);
        Assert.That(world.IsOwnershipLayerOn, Is.False);
        world.ToggleWorldMapCommand.Execute(null);
        Assert.That(Hotkey(world, Key.O), Does.Not.Contain(world.ToggleOwnershipLayerCommand));
        Assert.That(world.FocusedWorldMapArmy, Is.EqualTo(row.StackId), "kept until the next opening");

        world.ToggleWorldMapCommand.Execute(null);
        Assert.That(world.FocusedWorldMapArmy, Is.Null);
    }

    [Test]
    public void CenterOnZoomsInSoTheArmyIsInTheMiddleTest()
    {
        WorldMapLayout layout = WorldMapLayout.Create(Viewport, 400, 400).CenterOn(new WorldPosition(30, 150), WorldScreenViewModel.ArmyRowZoom);

        Assert.That(layout.Zoom, Is.EqualTo(WorldScreenViewModel.ArmyRowZoom));
        Point center = layout.CellToScreen(30, 150);
        Assert.That(center.X, Is.EqualTo(Viewport.Center.X).Within(1e-6));
        Assert.That(center.Y, Is.EqualTo(Viewport.Center.Y).Within(1e-6));

        // Already zoomed in further: the zoom stays.
        WorldMapLayout close = layout.ZoomAt(Viewport.Center, 2.0).CenterOn(new WorldPosition(100, 100), WorldScreenViewModel.ArmyRowZoom);
        Assert.That(close.Zoom, Is.EqualTo(WorldScreenViewModel.ArmyRowZoom * 2.0).Within(1e-9));
    }

    private static ImmutableBitmap Disc(int width, int height, WorldPosition center, int radius)
    {
        ImmutableBitmap.Builder builder = ImmutableBitmap.Create(width, height).ToBuilder();

        for (int y = Math.Max(0, center.Y - radius); y <= Math.Min(height - 1, center.Y + radius); y++)
        {
            for (int x = Math.Max(0, center.X - radius); x <= Math.Min(width - 1, center.X + radius); x++)
            {
                if ((x - center.X) * (x - center.X) + (y - center.Y) * (y - center.Y) <= radius * radius)
                {
                    builder.Set(x, y);
                }
            }
        }

        return builder.ToImmutable();
    }

    private static ImmutableBitmap Corners(int width, int height)
    {
        ImmutableBitmap.Builder builder = ImmutableBitmap.Create(width, height).ToBuilder();
        builder.Set(0, 0);
        builder.Set(width - 1, 0);
        builder.Set(0, height - 1);
        builder.Set(width - 1, height - 1);

        return builder.ToImmutable();
    }

    private static IRelayCommand[] Hotkey(WorldScreenViewModel world, Key key)
    {
        return WorldVisual.GetHotkeyCommands(world, key, KeyModifiers.None);
    }

    // Like WorldVisual's key handler: the first command that can run.
    private static void Press(WorldScreenViewModel world, Key key)
    {
        IRelayCommand? command = Array.Find(Hotkey(world, key), candidate => candidate.CanExecute(null));
        Assert.That(command, Is.Not.Null, $"{key} does nothing");
        command!.Execute(null);
    }

    private static (WorldScreenViewModel World, GameViewModel Game) CreateWorld(bool withEnemy = false)
    {
        WorldMap map = TestHelpers.SimpleMap(4, 1);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);
        WorldPlayer enemy = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Human, map);

        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("Leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 8, leadership: 6);
        IGameDefinitionProvider stackDefinitions = new TestGameDefinitionProviderBuilder()
            .AddUnit(leader)
            .Build();

        WorldStack stack = TestHelpers.SimpleStack(
            new WorldStackId("Stack1"),
            player.Id,
            new WorldPosition(0, 0),
            TestHelpers.StackUnitGrid(
                stackDefinitions,
                [(new WorldUnit(new WorldUnitId("leader"), leader.Id, 100, 0, 1, [], null, false), GridPosition.FrontBottom)]),
            movementPoints: 8);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithStack(stack)
            .WithSubrace(TestHelpers.NeutralSubrace);

        if (withEnemy)
        {
            WorldStack enemyStack = TestHelpers.SimpleStack(
                new WorldStackId("Enemy1"),
                enemy.Id,
                new WorldPosition(3, 0),
                TestHelpers.StackUnitGrid(
                    stackDefinitions,
                    [(new WorldUnit(new WorldUnitId("enemy"), leader.Id, 100, 0, 1, [], null, false), GridPosition.FrontBottom)]),
                movementPoints: 8);

            builder = builder
                .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
                .WithPlayer(enemy)
                .WithStack(enemyStack);
        }

        (GameSession session, _) = builder.BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return (world, gameViewModel);
    }
}
