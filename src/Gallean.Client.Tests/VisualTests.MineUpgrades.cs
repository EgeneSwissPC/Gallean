using Avalonia.Headless.NUnit;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade, large-map economy phase 2 (docs/large-map-economy.md): short numbers on the resource plate and the
// mine panel, on a real 256x256 custom map with the real pack.
public sealed partial class VisualTests
{
    private static readonly WorldPosition LargeMapCapital = new(20, 20);
    private static readonly WorldPosition LargeMapMine = new(26, 21);

    // A 256x256 map: the Empire's capital with its land, a gold mine on it, the Legions' capital far away.
    private async Task<(GameViewModel Game, GameView Window, GameModel Model, WorldScreenViewModel World)> StartLargeMapAsync(
        Sandbox sb,
        Func<WorldState, WorldState> setup)
    {
        (GameViewModel gameViewModel, GameView window, GameLoader loader) = InitializeMapEditor(sb);
        CustomMap map = CustomMap.Create("S600SC0000", "Mines", LargeMapRules.MinMapSize, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Undead]);
        Random random = new(3);
        map.Paint(LargeMapCapital, 8, CustomMapBrush.Land, WorldMapTerrain.Human, random);
        map.Paint(new WorldPosition(200, 200), 6, CustomMapBrush.Land, WorldMapTerrain.Undead, random);
        Assert.That(map.PlaceCapital(WorldRace.Human, LargeMapCapital), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Undead, new WorldPosition(200, 200)), Is.Null);
        Assert.That(map.PlaceResource(LargeMapMine, WorldResourceType.Gold), Is.Null);
        Assert.NotNull(loader.CreateMapStore()).Save(map);

        ScenarioConfiguration configuration = new(
            [new ScenarioPlayerConfiguration(WorldRace.Human, LordCategory.Warrior, new WorldObjectVariant(0), null, LeaderName: "")],
            WorldDifficulty.Average,
            Leader: null);
        (GameSession created, _) = loader.CreateScenario("S600SC0000", customScenario: null, configuration, Language.English);
        (GameSession session, IGameTextProvider texts) = loader.LoadScenario("S600SC0000", customScenario: null, setup(created.World.State), Language.English);
        GameModel gameModel = cleanupList.Add(new GameModel(session, texts, NullLog.Instance, SynchronousTaskScheduler.Instance));

        await gameModel.World.DispatchCommandAsync(new WorldStartGameCommand());
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        await WaitForWorldAsync(window);

        return (gameViewModel, window, gameModel, world);
    }

    private static WorldState WithHumanResources(WorldState state, WorldResourceSet resources)
    {
        WorldPlayer human = state.Players.Values.Single(player => player.Race == WorldRace.Human);

        return state with { Players = state.Players.SetItem(human.Id, human with { Resources = resources }) };
    }

    private static WorldState WithMine(WorldState state, Func<WorldResourceNode, WorldResourceNode> change)
    {
        WorldResourceNode node = state.ResourceNodes.Values.Single(candidate => candidate.Position == LargeMapMine);

        return state with { ResourceNodes = state.ResourceNodes.SetItem(node.Id, change(node)) };
    }

    // All six resources at int.MaxValue (2.1B on the plate) next to the top-left buttons, in English and Russian.
    [AvaloniaTest]
    public async Task LargeMapResourcePlateTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, _) = await StartLargeMapAsync(sb, state =>
            WithHumanResources(state, new WorldResourceSet(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue)));

        WorldPlayer human = model.Snapshot.WorldState.Players[model.Snapshot.ViewPlayerId];
        Assert.That(human.Resources.Gold, Is.EqualTo(int.MaxValue));
        await CaptureAsync(window, "1-en");

        SettingsScreenViewModel settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
        await SkipFramesAsync(20);
        await CaptureAsync(window, "2-ru");

        settings.InterfaceLanguage = Language.English;
    }

    // The mine panel: idle (Upgrade button with price), upgrading (after the button), paused after a capture (Resume
    // with the remaining share), Russian; then the right-click info popup of the upgrading mine.
    [AvaloniaTest]
    public async Task MinePanelTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, WorldScreenViewModel world) = await StartLargeMapAsync(sb, state =>
            WithHumanResources(state, new WorldResourceSet(1_250_000, 0, 0, 300, 0, 0)));

        world.ShowPositionInfo(LargeMapMine, LargeMapMine);
        await SkipFramesAsync(10);
        await CaptureAsync(window, "1-info-idle");
        world.HidePositionInfo();

        MineScreenViewModel panel = new(model, gameViewModel, LargeMapMine);
        gameViewModel.OpenScreen(panel);
        await SkipFramesAsync(10);
        Assert.That(panel.ActionLabel, Is.EqualTo("Upgrade to level 2"));
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.True);
        await CaptureAsync(window, "2-idle");

        await panel.UpgradeCommand.ExecuteAsync(null);
        await SkipFramesAsync(10);
        Assert.That(panel.HasAction, Is.False);
        await CaptureAsync(window, "3-upgrading");
        panel.CloseCommand.Execute(null);

        world.ShowPositionInfo(LargeMapMine, LargeMapMine);
        await SkipFramesAsync(10);
        await CaptureAsync(window, "4-info-upgrading");
        world.HidePositionInfo();
    }

    [AvaloniaTest]
    public async Task MinePanelPausedTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, _) = await StartLargeMapAsync(sb, state =>
        {
            WorldPlayer undead = state.Players.Values.Single(player => player.Race == WorldRace.Undead);
            WorldState withGold = WithHumanResources(state, new WorldResourceSet(0, 0, 0, 0, 0, 0));

            return WithMine(withGold, node => node with { Level = 2, Upgrade = new WorldResourceNodeUpgrade(undead.Id, TargetLevel: 3, TurnsDone: 1, TotalTurns: 3, Paused: true) });
        });

        MineScreenViewModel panel = new(model, gameViewModel, LargeMapMine);
        gameViewModel.OpenScreen(panel);
        await SkipFramesAsync(10);
        // 2 of 3 turns left = 66 % of 1000 = 660 gold; the player has only the turn-1 income: red price, button disabled.
        Assert.That(panel.ActionLabel, Is.EqualTo("Resume upgrade"));
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.False);
        await CaptureAsync(window, "1-paused");

        // View-model texts are built when the panel opens: reopen it after switching the language, as a player would.
        panel.CloseCommand.Execute(null);
        SettingsScreenViewModel settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
        gameViewModel.OpenScreen(new MineScreenViewModel(model, gameViewModel, LargeMapMine));
        await SkipFramesAsync(20);
        await CaptureAsync(window, "2-paused-ru");
        settings.InterfaceLanguage = Language.English;
    }
}
