using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade: full-screen world map overlay, phase 1 (docs/world-map-overlay.md).
public sealed partial class VisualTests
{
    // S107: M opens the map (the real key path), zoomed in at the hero, a left click closes it and moves the camera
    // there, Esc closes it again.
    [AvaloniaTest]
    public async Task WorldMapTest()
    {
        using Sandbox sb = Sandbox.Create();

        GameModel gameModel = LoadScenario(null);
        (GameViewModel gameViewModel, GameView window) = Initialize(sb, BaseWidth, BaseHeight);

        await gameModel.World.DispatchCommandAsync(new WorldStartGameCommand());
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);

        WorldScreenView view = await WaitForWorldAsync(window);

        window.KeyPress(Key.M, RawInputModifiers.None, PhysicalKey.M, "m");
        window.KeyRelease(Key.M, RawInputModifiers.None, PhysicalKey.M, "m");
        Assert.That(world.IsWorldMapOpen, Is.True);

        WorldMapVisual map = view.WorldMap;
        await WaitForWorldMapImageAsync(map);
        await CaptureAsync(window, "1-open");

        // Phase 2: it opens fitted to the explored land.
        WorldMapLayout layout = Assert.NotNull(map.Layout);
        WorldState state = gameModel.Snapshot.WorldState;
        WorldMap worldMap = state.Map;
        Assert.That(layout, Is.EqualTo(WorldMapLayout.CreateFitted(layout.Viewport, worldMap.Width, worldMap.Height, state.Players[gameModel.Snapshot.ViewPlayerId].FogOfWar)));
        await TestContext.Out.WriteLineAsync($"S107 opens at zoom {layout.Zoom:F2}");

        WorldStack hero = state.Stacks.Values.First(stack => stack.OwnerId == gameModel.Snapshot.ViewPlayerId);
        Point heroPoint = layout.CellToScreen(hero.Position.X, hero.Position.Y);
        map.ZoomAt(heroPoint, 3.0);
        await WaitForWorldMapDetailAsync(map);

        // Phase 2: hovering the hero names it; O tints the owned land.
        layout = Assert.NotNull(map.Layout);
        window.MouseMove(Assert.NotNull(map.TranslatePoint(layout.CellToScreen(hero.Position.X, hero.Position.Y), window)));
        await SkipFramesAsync(5);
        await TestContext.Out.WriteLineAsync($"hover: {world.WorldMapHoverText}");
        // The hero stands in the capital's entrance: the label names the capital (cities win over armies inside).
        Assert.That(world.WorldMapHoverText, Is.Not.Null);
        window.KeyPress(Key.O, RawInputModifiers.None, PhysicalKey.O, "o");
        window.KeyRelease(Key.O, RawInputModifiers.None, PhysicalKey.O, "o");
        await SkipFramesAsync(5);
        Assert.That(world.IsOwnershipLayerOn, Is.True);
        Assert.That(map.OwnershipData, Is.Not.Null);
        await CaptureAsync(window, "2-zoomed");

        // A click a few tiles from the hero: the overlay closes and the camera goes there.
        layout = Assert.NotNull(map.Layout);
        Point target = layout.CellToScreen(hero.Position.X + 6, hero.Position.Y - 4);
        WorldPosition expected = Assert.NotNull(map.GetCellAt(target));
        Assert.That(expected, Is.EqualTo(new WorldPosition(hero.Position.X + 6, hero.Position.Y - 4)));
        Point windowPoint = Assert.NotNull(map.TranslatePoint(target, window));
        window.MouseDown(windowPoint, MouseButton.Left);
        window.MouseUp(windowPoint, MouseButton.Left);
        await SkipFramesAsync(10);

        Assert.That(world.IsWorldMapOpen, Is.False);
        Assert.That(world.CameraFocus, Is.EqualTo(expected));
        Assert.That(gameViewModel.TopScreen, Is.SameAs(world));
        await CaptureAsync(window, "3-after-click");

        // Esc closes the map without opening the game menu.
        world.ToggleWorldMapCommand.Execute(null);
        await SkipFramesAsync(5);

        // W/A/S/D move the open map (zoomed in first, at zoom 1 there is nothing to move); the camera behind stays put.
        map.ZoomAt(new Point(map.Bounds.Width / 2, map.Bounds.Height / 2), 3.0);
        await SkipFramesAsync(2);
        WorldMapLayout beforeKeys = Assert.NotNull(map.Layout);
        Point cameraBefore = view.Camera.Center;
        window.KeyPress(Key.D, RawInputModifiers.None, PhysicalKey.D, "d");
        await SkipFramesAsync(2);
        window.KeyRelease(Key.D, RawInputModifiers.None, PhysicalKey.D, "d");
        await SkipFramesAsync(2);
        WorldMapLayout afterKeys = Assert.NotNull(map.Layout);
        // Headless frames don't run in real time, so check the direction only (the speed is covered by KeysPanTest):
        // the centre moved towards the screen's right (x - y grows) and the camera behind didn't move.
        double differenceBefore = beforeKeys.CenterCell.X - beforeKeys.CenterCell.Y;
        double differenceAfter = afterKeys.CenterCell.X - afterKeys.CenterCell.Y;
        await TestContext.Out.WriteLineAsync($"D moved the map centre from {beforeKeys.CenterCell} to {afterKeys.CenterCell}");
        Assert.That(differenceAfter, Is.GreaterThan(differenceBefore));
        await SkipFramesAsync(5);
        Assert.That(map.Layout, Is.EqualTo(afterKeys), "the map keeps moving after D is released");
        Assert.That(view.Camera.Center, Is.EqualTo(cameraBefore));
        Assert.That(world.IsWorldMapOpen, Is.True);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await SkipFramesAsync(5);
        Assert.That(world.IsWorldMapOpen, Is.False);
        Assert.That(gameViewModel.TopScreen, Is.SameAs(world));
    }

    // A 1024x1024 map with a large explored area around the player's capital: the whole map, zoomed in on the
    // capital, zoomed in fully.
    [AvaloniaTest]
    public async Task WorldMapLargeTest()
    {
        using Sandbox sb = Sandbox.Create();

        WorldPosition capital = new(150, 150);
        (GameViewModel gameViewModel, GameView window, GameLoader loader) = InitializeMapEditor(sb);
        CustomMap custom = CustomMap.Create("S600SC0000", "World map", 1024, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Undead]);
        Random random = new(5);

        Assert.That(custom.Paint(new WorldPosition(320, 200), 30, CustomMapBrush.Water, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(custom.Paint(new WorldPosition(200, 360), 24, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(custom.Paint(new WorldPosition(420, 420), 18, CustomMapBrush.Mountain, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(custom.Paint(new WorldPosition(90, 330), 16, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random), Is.True);
        Assert.That(custom.Paint(new WorldPosition(capital.X + 2, capital.Y + 2), 20, CustomMapBrush.Land, WorldMapTerrain.Human, random), Is.True);
        Assert.That(custom.Paint(new WorldPosition(880, 880), 20, CustomMapBrush.Land, WorldMapTerrain.Undead, random), Is.True);
        Assert.That(custom.PlaceCapital(WorldRace.Human, capital), Is.Null);
        Assert.That(custom.PlaceCapital(WorldRace.Undead, new WorldPosition(878, 878)), Is.Null);
        Assert.That(custom.PlaceVillage(new WorldPosition(240, 120), 2, WorldRace.Neutral, "Ford").Error, Is.Null);
        Assert.That(custom.PlaceVillage(new WorldPosition(130, 260), 3, WorldRace.Human, "Hill").Error, Is.Null);
        Assert.That(custom.PlaceVillage(new WorldPosition(380, 300), 1, WorldRace.Neutral, "Reed").Error, Is.Null);
        Assert.That(custom.PlaceRuin(new WorldPosition(270, 280), 1, "Old keep").Error, Is.Null);
        Assert.That(custom.PlaceSite(new WorldPosition(180, 220), CustomMapSiteType.Merchant, 1, "Shop", "Welcome.").Error, Is.Null);
        Assert.That(custom.PlaceResource(new WorldPosition(160, 140), WorldResourceType.Gold), Is.Null);
        Assert.That(custom.PlaceResource(new WorldPosition(300, 120), WorldResourceType.LifeMana), Is.Null);
        Assert.NotNull(loader.CreateMapStore()).Save(custom);

        ScenarioConfiguration configuration = new(
            [new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")],
            WorldDifficulty.Average,
            Leader: null);
        (GameSession created, _) = loader.CreateScenario("S600SC0000", customScenario: null, configuration, Language.English);
        WorldState createdState = created.World.State;
        WorldPlayer human = createdState.Players.Values.Single(player => player.Race == WorldRace.Human);
        ImmutableBitmap.Builder fog = human.FogOfWar.ToBuilder();

        // Explored: a rough disc of 330 tiles around the capital.
        for (int y = 0; y < 1024; y++)
        {
            for (int x = 0; x < 1024; x++)
            {
                double dx = x - capital.X;
                double dy = y - capital.Y;
                double wobble = 30 * Math.Sin(Math.Atan2(dy, dx) * 5);

                if (Math.Sqrt(dx * dx + dy * dy) < 300 + wobble)
                {
                    fog.Set(x, y);
                }
            }
        }

        WorldState explored = createdState with { Players = createdState.Players.SetItem(human.Id, human with { FogOfWar = fog.ToImmutable() }) };
        (GameSession session, IGameTextProvider texts) = loader.LoadScenario("S600SC0000", customScenario: null, explored, Language.English);
        GameModel gameModel = cleanupList.Add(new GameModel(session, texts, NullLog.Instance, SynchronousTaskScheduler.Instance));

        await gameModel.World.DispatchCommandAsync(new WorldStartGameCommand());
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        WorldScreenView view = await WaitForWorldAsync(window);

        world.ToggleWorldMapCommand.Execute(null);
        WorldMapVisual map = view.WorldMap;
        await WaitForWorldMapImageAsync(map);

        // Phase 2: it opens fitted to the explored disc, not the whole 1024 map; zooming out still shows everything.
        WorldMapLayout layout = Assert.NotNull(map.Layout);
        await TestContext.Out.WriteLineAsync($"1024 map opens at zoom {layout.Zoom:F2}");
        Assert.That(layout.Zoom, Is.GreaterThan(1.5));
        await WaitForWorldMapDetailIfZoomedAsync(map);
        await CaptureAsync(window, "1-fitted");

        map.ZoomAt(layout.Viewport.Center, 1e-6);
        Assert.That(Assert.NotNull(map.Layout).Zoom, Is.EqualTo(WorldMapLayout.MinZoom));
        await SkipFramesAsync(5);
        await CaptureAsync(window, "1-whole");

        layout = Assert.NotNull(map.Layout);
        map.ZoomAt(layout.CellToScreen(capital.X + 2, capital.Y + 2), 8.0);
        await WaitForWorldMapDetailAsync(map);

        // Phase 2: the ownership layer over the Empire's land; building it on 1024x1024 is timed.
        WorldState ownershipState = gameModel.Snapshot.WorldState;
        System.Diagnostics.Stopwatch buildWatch = System.Diagnostics.Stopwatch.StartNew();
        WorldMapOwnership ownershipData = WorldMapOwnership.Build(ownershipState, ownershipState.Players[gameModel.Snapshot.ViewPlayerId].FogOfWar);
        long buildMs = buildWatch.ElapsedMilliseconds;
        using (SkiaSharp.SKImage ownershipImage = ownershipData.ToImage(ownershipState))
        {
            await TestContext.Out.WriteLineAsync($"ownership 1024: data {buildMs} ms, data + image {buildWatch.ElapsedMilliseconds} ms");
        }

        System.Diagnostics.Stopwatch ownershipWatch = System.Diagnostics.Stopwatch.StartNew();
        world.ToggleOwnershipLayerCommand.Execute(null);
        await SkipFramesAsync(2);
        Assert.That(map.OwnershipData, Is.Not.Null);
        await TestContext.Out.WriteLineAsync($"ownership layer on after {ownershipWatch.ElapsedMilliseconds} ms (incl. 2 frames)");
        await CaptureAsync(window, "2-zoomed");

        layout = Assert.NotNull(map.Layout);
        map.ZoomAt(layout.CellToScreen(capital.X + 2, capital.Y + 2), 1e6);
        await WaitForWorldMapDetailAsync(map);
        await TestContext.Out.WriteLineAsync($"max zoom {Assert.NotNull(map.Layout).Zoom:F1}, tile half width {Assert.NotNull(map.Layout).Current.HalfWidth:F1} px");
        await CaptureAsync(window, "3-max");

        // Closing drops the big image.
        world.ToggleWorldMapCommand.Execute(null);
        await SkipFramesAsync(5);
        Assert.That(map.HasWorldMapImage, Is.False);
    }

    // Phase 2: S107 with 14 more armies (copies of the hero carrying 0-13 potions, some with dead units): the army list
    // down the side scrolls, a click on a row centres the map on that army, the ownership layer is on.
    [AvaloniaTest]
    public async Task WorldMapArmiesTest()
    {
        await WorldMapArmiesAsync(russian: false);
    }

    [AvaloniaTest]
    public async Task WorldMapRussianTest()
    {
        await WorldMapArmiesAsync(russian: true);
    }

    private async Task WorldMapArmiesAsync(bool russian)
    {
        using Sandbox sb = Sandbox.Create();

        GameModel baseModel = LoadScenario(null);
        WorldState baseState = baseModel.Snapshot.WorldState;
        WorldPlayerId viewer = baseModel.Snapshot.ViewPlayerId;
        WorldStack hero = baseState.Stacks.Values.First(stack => stack.OwnerId == viewer);
        WorldPlan plan = WorldPlan.For(baseState);
        ItemDefinitionId potion = new("G000IG0005");
        System.Collections.Immutable.ImmutableSortedDictionary<WorldStackId, WorldStack> stacks = baseState.Stacks;
        int copies = 0;

        // Free land tiles two apart (every army reveals the land around it when the game starts), nearest to the hero first.
        IEnumerable<(int X, int Y)> offsets =
            from dy in Enumerable.Range(-8, 17)
            from dx in Enumerable.Range(-8, 17)
            where (dx != 0 || dy != 0) && dx % 2 == 0 && dy % 2 == 0
            orderby dx * dx + dy * dy, dy, dx
            select (dx, dy);

        foreach ((int X, int Y) offset in offsets)
        {
            WorldPosition position = new(hero.Position.X + offset.X, hero.Position.Y + offset.Y);

            if (copies >= 14 || !baseState.Map.IsValidPosition(position) ||
                baseState.Map.GetCellAt(position).Terrain == WorldMapTerrain.Water ||
                plan.GetStackAt(position) is not null || plan.GetFortificationAt(position) is not null)
            {
                continue;
            }

            UnitGrid<WorldUnit> units = hero.Units;

            // Every third copy has two soldiers, one of them dead (dead units stay in the army).
            if (copies % 3 == 2)
            {
                UnitGrid<WorldUnit>.Builder builder = new();
                List<GridPosition> free = [GridPosition.FrontBottom, GridPosition.FrontCenter, GridPosition.FrontTop, GridPosition.BackBottom, GridPosition.BackCenter, GridPosition.BackTop];

                foreach ((WorldUnit unit, GridPosition gridPosition) in hero.Units.GetUnits())
                {
                    builder.Place(unit, gridPosition, baseModel.Definitions.GetUnit(unit.DefinitionId).IsLarge);
                    free.Remove(gridPosition);
                }

                UnitDefinitionId soldier = baseModel.Definitions.GetRace(baseState.Players[viewer].Race).Units[0];
                builder.Place(new WorldUnit(new WorldUnitId($"Copy{copies:D2}Alive"), soldier, 10, 0, 1, [], null, false), free[0], false);
                builder.Place(new WorldUnit(new WorldUnitId($"Copy{copies:D2}Dead"), soldier, 0, 0, 1, [], null, false), free[1], false);
                units = builder.Build();
            }

            WorldStack copy = hero with
            {
                Id = new WorldStackId($"Copy{copies:D2}"),
                Position = position,
                Units = units,
                Inventory = new WorldInventory([.. Enumerable.Range(0, copies).Select(i => new WorldItem(new WorldItemId($"Copy{copies:D2}Item{i}"), potion, Charges: null))])
            };

            stacks = stacks.Add(copy.Id, copy);
            copies++;
        }

        Assert.That(copies, Is.EqualTo(14), "not enough free explored tiles near the hero");

        GameModel gameModel = LoadScenario(baseState with { Stacks = stacks });
        (GameViewModel gameViewModel, GameView window) = Initialize(sb, BaseWidth, BaseHeight);
        SettingsScreenViewModel? settings = russian ? new(gameViewModel) { InterfaceLanguage = Language.Russian } : null;

        try
        {
            await gameModel.World.DispatchCommandAsync(new WorldStartGameCommand());
            WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
            gameViewModel.ShowScreen(world);
            WorldScreenView view = await WaitForWorldAsync(window);

            world.ToggleWorldMapCommand.Execute(null);
            world.ToggleOwnershipLayerCommand.Execute(null);
            WorldMapVisual map = view.WorldMap;
            await WaitForWorldMapImageAsync(map);
            await SkipFramesAsync(5);

            Assert.That(world.WorldMapArmies.Count, Is.EqualTo(15));
            await TestContext.Out.WriteLineAsync(string.Join(Environment.NewLine, world.WorldMapArmies.Select(row => $"{row.StackId}: {row.LeaderName} {row.LeadershipText} {row.UnitsText} {row.ItemValue.Resources.Gold} gold")));

            // A real click on the third row: the map centres on that army, the overlay stays open.
            Button[] rows = [.. view.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("world-map-army-row"))];
            Button third = rows[2];
            WorldMapArmyRowViewModel thirdRow = (WorldMapArmyRowViewModel)third.DataContext!;
            Point thirdPoint = Assert.NotNull(third.TranslatePoint(new Point(third.Bounds.Width / 2, third.Bounds.Height / 2), window));
            window.MouseDown(thirdPoint, MouseButton.Left);
            window.MouseUp(thirdPoint, MouseButton.Left);
            await SkipFramesAsync(10);
            Assert.That(world.IsWorldMapOpen, Is.True);
            Assert.That(world.FocusedWorldMapArmy, Is.EqualTo(thirdRow.StackId));
            WorldPosition thirdPosition = gameModel.Snapshot.WorldState.Stacks[thirdRow.StackId].Position;
            WorldMapLayout layout = Assert.NotNull(map.Layout);
            Point centred = layout.CellToScreen(thirdPosition.X, thirdPosition.Y);
            Assert.That(centred.X, Is.EqualTo(layout.Viewport.Center.X).Within(1.0));
            Assert.That(centred.Y, Is.EqualTo(layout.Viewport.Center.Y).Within(1.0));
            Assert.That(world.CameraFocus, Is.EqualTo(thirdPosition));
            await WaitForWorldMapDetailIfZoomedAsync(map);

            // Hover the hero for the label.
            window.MouseMove(Assert.NotNull(map.TranslatePoint(layout.CellToScreen(hero.Position.X, hero.Position.Y), window)));
            await SkipFramesAsync(5);
            await TestContext.Out.WriteLineAsync($"hover: {world.WorldMapHoverText}");
            Assert.That(world.WorldMapHoverText, Is.Not.Null);
            await CaptureAsync(window, "1-list");

            // Scrolled to the end, the last row is whole inside the list.
            ScrollViewer scroll = view.WorldMapArmiesScroll;
            Assert.That(scroll.Extent.Height, Is.GreaterThan(scroll.Viewport.Height), "15 armies need a scroll bar at 1366x768");
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            await SkipFramesAsync(5);
            Button last = view.GetVisualDescendants().OfType<Button>().Last(button => button.Classes.Contains("world-map-army-row"));
            Point lastBottom = Assert.NotNull(last.TranslatePoint(new Point(0, last.Bounds.Height), scroll));
            Point lastTop = Assert.NotNull(last.TranslatePoint(default, scroll));
            Assert.That(lastTop.Y, Is.GreaterThanOrEqualTo(0));
            Assert.That(lastBottom.Y, Is.LessThanOrEqualTo(scroll.Viewport.Height + 0.5));
            await CaptureAsync(window, "2-list-end");
        }
        finally
        {
            if (settings is not null)
            {
                settings.InterfaceLanguage = Language.English;
            }
        }
    }

    private static async Task WaitForWorldMapDetailIfZoomedAsync(WorldMapVisual map)
    {
        for (int i = 0; i < 40; i++)
        {
            await SkipFramesAsync(5);

            if (map.HasCurrentDetail)
            {
                break;
            }
        }

        await SkipFramesAsync(5);
    }

    private static async Task WaitForWorldMapImageAsync(WorldMapVisual map)
    {
        for (int i = 0; i < 2000 && !map.HasWorldMapImage; i++)
        {
            await SkipFramesAsync(5);
        }

        Assert.That(map.HasWorldMapImage, Is.True, "the world map image was never built");
    }

    private static async Task WaitForWorldMapDetailAsync(WorldMapVisual map)
    {
        for (int i = 0; i < 2000 && !map.HasCurrentDetail; i++)
        {
            await SkipFramesAsync(5);
        }

        Assert.That(map.HasCurrentDetail, Is.True, "the zoomed-in detail was never drawn");
        await SkipFramesAsync(5);
    }
}
