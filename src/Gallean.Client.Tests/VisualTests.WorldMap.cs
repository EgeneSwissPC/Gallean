using Avalonia;
using Avalonia.Headless;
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

        WorldMapLayout layout = Assert.NotNull(map.Layout);
        WorldState state = gameModel.Snapshot.WorldState;
        WorldStack hero = state.Stacks.Values.First(stack => stack.OwnerId == gameModel.Snapshot.ViewPlayerId);
        Point heroPoint = layout.CellToScreen(hero.Position.X, hero.Position.Y);
        map.ZoomAt(heroPoint, 3.0);
        await WaitForWorldMapDetailAsync(map);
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
        await CaptureAsync(window, "1-whole");

        WorldMapLayout layout = Assert.NotNull(map.Layout);
        map.ZoomAt(layout.CellToScreen(capital.X + 2, capital.Y + 2), 8.0);
        await WaitForWorldMapDetailAsync(map);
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
