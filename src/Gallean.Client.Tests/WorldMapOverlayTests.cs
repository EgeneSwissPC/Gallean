using Avalonia;
using Avalonia.Input;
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

    private static (WorldScreenViewModel World, GameViewModel Game) CreateWorld()
    {
        WorldMap map = TestHelpers.SimpleMap(4, 1);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);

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

        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithStack(stack)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return (world, gameViewModel);
    }
}
