using Avalonia.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Entities.GameData;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (v0.21.0 merge, decision Q5): Ctrl+G flips the saved Map grid setting in the world view and in the
// map editor, so both always agree; plain G stays Continue path in the game.
public sealed class MapGridKeyTests
{
    private static WorldScreenViewModel CreateWorld(GameViewModel game)
    {
        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("Leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 20, leadership: 6);
        WorldMap map = TestHelpers.SimpleMap(8, 8);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);
        IGameDefinitionProvider stackDefinitions = new TestGameDefinitionProviderBuilder().AddUnit(leader).Build();
        WorldStack stack = TestHelpers.SimpleStack(
            new WorldStackId("Hero"),
            player.Id,
            new WorldPosition(2, 2),
            TestHelpers.StackUnitGrid(stackDefinitions, [(new WorldUnit(new WorldUnitId("hero"), leader.Id, 100, 0, 1, [], null, false), GridPosition.FrontBottom)]),
            movementPoints: 20);

        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithStack(stack)
            .BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        WorldScreenViewModel world = new(gameModel, game, new RandomProvider(0));
        game.ShowScreen(world);
        world.CompleteGameStart();

        return world;
    }

    [Test]
    public async Task GameCtrlGTogglesTheSavedGridTest()
    {
        using Sandbox sb = Sandbox.Create();
        using GameViewModel game = new TestGameViewModelBuilder().WithSettingsStore(new GameSettingsStore(sb.GetPath("config"))).Build();
        WorldScreenViewModel world = CreateWorld(game);

        Assert.That(game.Settings.MapGrid, Is.False);
        Assert.That(world.RenderRequest.MapGridEnabled, Is.False);
        Assert.That(WorldVisual.GetHotkeyCommands(world, Key.G, KeyModifiers.None), Is.EqualTo(new object[] { world.ContinuePathCommand }), "Plain G stays Continue path.");

        CommunityToolkit.Mvvm.Input.IRelayCommand? command = WorldVisual.ResolveHotkeyCommand(WorldVisual.GetHotkeyCommands(world, Key.G, KeyModifiers.Control));
        Assert.That(command, Is.SameAs(world.ToggleMapGridCommand));
        command!.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.True);
        Assert.That(world.RenderRequest.MapGridEnabled, Is.True);
        Assert.That((await new GameSettingsStore(sb.GetPath("config")).TryLoadAsync())?.MapGrid, Is.True, "Saved like the settings checkbox.");

        world.ToggleMapGridCommand.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.False);
        Assert.That(world.RenderRequest.MapGridEnabled, Is.False);
        Assert.That((await new GameSettingsStore(sb.GetPath("config")).TryLoadAsync())?.MapGrid, Is.False);
    }

    [Test]
    public async Task EditorCtrlGTogglesTheSavedGridTest()
    {
        using Sandbox sb = Sandbox.Create();
        GameLoader loader = new(new RandomProvider(0), GameDataCommon.Path, mod: null, sb.GetPath("maps"));
        using GameViewModel game = new TestGameViewModelBuilder()
            .WithGameLoader(loader)
            .WithSaveStore(new GameSaveStore(sb.GetPath("saves"), 10))
            .WithSettingsStore(new GameSettingsStore(sb.GetPath("config")))
            .WithSettings(GameSettings.Default with { MapGrid = true })
            .Build();

        game.ShowMapEditorCommand.Execute(null);
        MapEditorMenuScreenViewModel menu = Assert.IsOfType<MapEditorMenuScreenViewModel>(game.RootScreen);
        menu.Name = "Grid";
        menu.SelectedSize = menu.Sizes.Single(size => size.Value == 48);

        foreach (MapEditorRaceOption race in menu.Races)
        {
            race.IsSelected = race.Race is WorldRace.Human or WorldRace.Dwarf;
        }

        await menu.CreateCommand.ExecuteAsync(null);
        MapEditorScreenViewModel editor = Assert.IsOfType<MapEditorScreenViewModel>(game.RootScreen);

        Assert.That(editor.RenderRequest.MapGridEnabled, Is.True, "The editor follows the game's setting.");
        Assert.That(MapEditorVisual.GetControlKeyCommand(editor, Key.G), Is.SameAs(editor.ToggleMapGridCommand));
        Assert.That(MapEditorVisual.GetControlKeyCommand(editor, Key.Z), Is.SameAs(editor.UndoCommand));

        MapEditorVisual.GetControlKeyCommand(editor, Key.G)!.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.False);
        Assert.That(editor.RenderRequest.MapGridEnabled, Is.False);
        Assert.That((await new GameSettingsStore(sb.GetPath("config")).TryLoadAsync())?.MapGrid, Is.False, "Saved, so the game shows the same.");

        editor.ToggleMapGridCommand.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.True);
        Assert.That(editor.RenderRequest.MapGridEnabled, Is.True);
    }
}
