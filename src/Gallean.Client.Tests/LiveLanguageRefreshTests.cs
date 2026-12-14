using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Entities.GameData;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (live language refresh): texts that must follow a language switch made in the settings while the
// screen showing them stays open (tooltips bound to computed texts, the battle AI picker, game texts in a battle).
[NonParallelizable]
public sealed class LiveLanguageRefreshTests
{
    [SetUp]
    public void SetUp()
    {
        new TextCatalog([]).MakeCurrent();
    }

    [TearDown]
    public void TearDown()
    {
        new TextCatalog([]).MakeCurrent();
    }

    private static ComboBox FindComboBox(Window window, object itemsSource)
    {
        return window.GetVisualDescendants().OfType<ComboBox>().Single(box => ReferenceEquals(box.ItemsSource, itemsSource));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 3000 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.That(condition(), Is.True);
    }

    [AvaloniaTest]
    public void SettingsAiTooltipsTest()
    {
        using Sandbox sb = Sandbox.Create();
        using GameViewModel gameViewModel = new TestGameViewModelBuilder()
            .WithSaveStore(new GameSaveStore(sb.GetPath("saves"), 10))
            .WithSettingsStore(new GameSettingsStore(sb.GetPath("config")))
            .Build();

        SettingsScreenViewModel settings = new(gameViewModel);
        GameView window = new() { DataContext = gameViewModel };
        gameViewModel.ShowScreen(settings);
        window.Show();

        ComboBox worldAiBox = FindComboBox(window, settings.WorldAis);
        ComboBox battleAiBox = FindComboBox(window, settings.BattleAis);

        Assert.That(ToolTip.GetTip(worldAiBox), Is.EqualTo("The original AI: balances economy, armies and exploration."));
        Assert.That(ToolTip.GetTip(battleAiBox), Is.EqualTo("The original battle AI."));

        settings.InterfaceLanguage = Language.Russian;
        window.UpdateLayout();

        Assert.That(gameViewModel.Language, Is.EqualTo(Language.Russian));
        Assert.That(ToolTip.GetTip(worldAiBox), Is.EqualTo("Исходный ИИ: развивает экономику, армии и разведку."));
        Assert.That(ToolTip.GetTip(battleAiBox), Is.EqualTo("Исходный ИИ сражений."));

        window.Close();
    }

    // A real scenario and a battle of real units (the asset pack is needed for the battle screen), the language
    // switched through the battle's game menu and the settings, as a player does it.
    [AvaloniaTest]
    public async Task BattleTopBarTest()
    {
        AssetProvider assets = TestAssets.LoadOrIgnore();
        using IDisposable? assetsLifetime = assets as IDisposable;
        using Sandbox sb = Sandbox.Create();
        using GameViewModel gameViewModel = new TestGameViewModelBuilder()
            .WithAssets(assets)
            .WithSaveStore(new GameSaveStore(sb.GetPath("saves"), 10))
            .WithSettingsStore(new GameSettingsStore(sb.GetPath("config")))
            .Build();

        GameView window = new() { DataContext = gameViewModel };
        AssetScope.SetAssets(window, assets);
        AudioScope.SetAudio(window, new NullAudioPlayer());
        window.Show();

        await gameViewModel.ShowMainMenuCommand.ExecuteAsync(null);
        await gameViewModel.StartGameCommand.ExecuteAsync(new GameConfiguration("S107SC0000", Configuration: null, CustomScenarioId: null, ModId: null));

        if (gameViewModel.TopScreen is BriefingScreenViewModel briefing)
        {
            await briefing.ContinueCommand.ExecuteAsync(null);
        }

        WorldScreenViewModel world = Assert.IsOfType<WorldScreenViewModel>(gameViewModel.RootScreen);
        window.UpdateLayout();

        // The world's resource plate (rows are records, re-read by GameView through a converter binding).
        List<Control> resourceTips = [.. window.GetVisualDescendants().OfType<ResourceSetView>().SelectMany(view => view.GetVisualDescendants().OfType<StackPanel>()).Where(panel => panel.DataContext is ResourceSetItemViewModel)];
        Assert.That(resourceTips.Select(ToolTip.GetTip), Does.Contain("Gold"));

        BattleScreenViewModel battle = await StartBattleAsync(gameViewModel, world);
        window.UpdateLayout();

        string pickedAi = AiBrainRegistry.BattleBrains.Select(info => info.Id).First(id => id != AiBrainRegistry.ClassicId);
        battle.SelectedPlayerAi = battle.PlayerAis.Single(option => option.Value == pickedAi);
        window.UpdateLayout();

        Button instantResolve = window.GetVisualDescendants().OfType<Button>().Single(button => ReferenceEquals(button.Command, battle.AutoResolveCommand));
        ComboBox playerAiBox = window.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "PlayerAiBox");
        BattleUnitCardViewModel englishUnit = Assert.NotNull(battle.CurrentUnit);

        Assert.That(ToolTip.GetTip(instantResolve), Is.EqualTo("Resolve the battle automatically"));
        Assert.That(battle.StatusText, Is.EqualTo("Round 1"));
        Assert.That(playerAiBox.SelectedItem, Is.SameAs(battle.SelectedPlayerAi));

        gameViewModel.EscapeCommand.Execute(null);
        GameMenuViewModel menu = Assert.IsOfType<GameMenuViewModel>(gameViewModel.TopScreen);
        Assert.That(menu.SaveTip, Is.EqualTo("Saving is not allowed during battle"));

        gameViewModel.OpenSettingsCommand.Execute(null);
        SettingsScreenViewModel settings = Assert.IsOfType<SettingsScreenViewModel>(gameViewModel.TopScreen);

        try
        {
            settings.InterfaceLanguage = Language.Russian;
            await WaitForAsync(() => gameViewModel.Language == Language.Russian);
            window.UpdateLayout();

            Assert.That(ToolTip.GetTip(instantResolve), Is.EqualTo("Завершить бой автоматически"));
            Assert.That(battle.StatusText, Is.EqualTo("Раунд 1"));
            Assert.That(menu.SaveTip, Is.EqualTo("Нельзя сохраняться во время боя"));

            // The picker shows the names in Russian and keeps the chosen AI.
            Assert.That(battle.PlayerAis.Select(option => option.Label), Is.EqualTo(AiBrainRegistry.BattleBrains.Select(info => AiBrainFormatter.FormatName(info.Id))));
            Assert.That(battle.PlayerAis.Select(option => option.Label), Does.Contain("Классический"));
            Assert.That(battle.SelectedPlayerAi!.Value, Is.EqualTo(pickedAi));
            Assert.That(battle.PlayerAis, Does.Contain(battle.SelectedPlayerAi));
            Assert.That(playerAiBox.ItemsSource, Is.SameAs(battle.PlayerAis));
            Assert.That(playerAiBox.SelectedItem, Is.SameAs(battle.SelectedPlayerAi));

            Assert.That(resourceTips.Select(ToolTip.GetTip), Does.Contain("Золото").And.No.EqualTo("Gold"));

            // Unit names come from the game texts, reloaded in the new language.
            BattleUnitCardViewModel russianUnit = Assert.NotNull(battle.CurrentUnit);
            Assert.That(russianUnit.UnitId, Is.EqualTo(englishUnit.UnitId));
            Assert.That(russianUnit.Name, Is.Not.EqualTo(englishUnit.Name));
            Assert.That(russianUnit.Name, Does.Match("[А-Яа-яЁё]"));
        }
        finally
        {
            settings.InterfaceLanguage = Language.English;
            await WaitForAsync(() => gameViewModel.Language == Language.English);
            window.Close();
        }
    }

    private static async Task<BattleScreenViewModel> StartBattleAsync(GameViewModel gameViewModel, WorldScreenViewModel world)
    {
        GameModel gameModel = world.GameModel;
        WorldRaceDefinition attackers = gameModel.Definitions.GetRace(WorldRace.Human);
        WorldRaceDefinition defenders = gameModel.Definitions.GetRace(WorldRace.Undead);
        BattleStateBuilder builder = new(gameModel.Definitions);

        builder.Add(MakeBattleUnit(0, attackers.Leaders[0], BattleSide.Attacker, gameModel));
        builder.Add(MakeBattleUnit(1, attackers.Units[0], BattleSide.Attacker, gameModel));
        builder.Add(MakeBattleUnit(2, defenders.Leaders[0], BattleSide.Defender, gameModel));
        builder.Add(MakeBattleUnit(3, defenders.Units[0], BattleSide.Defender, gameModel));

        EngineContext engine = new(new RandomProvider(0), gameModel.Definitions, gameModel.Stats, GameScenarioProvider.Empty, new GlobalVariables());

        await gameModel.RunAsync(() =>
        {
            gameModel.Session.StartBattle(new BattleSession(
                engine,
                builder.Build(BattleModifiers.None, TestHelpers.SimpleBattleInfo()),
                NullBattleUnitUpgradeResolver.Instance,
                _ => { },
                isAttackerAi: false,
                isDefenderAi: false,
                canAutoResolve: true,
                new WorldPosition(0, 0)));
        });

        MusicQueue music = MusicQueue.Create([new AssetSoundKey.BattleMusic(Variant: 0) { ModId = null }], isLooping: true);

        return Assert.NotNull(await gameViewModel.ShowBattleAsync(world, music));
    }

    private static BattleUnit MakeBattleUnit(int id, UnitDefinitionId definitionId, BattleSide side, GameModel gameModel)
    {
        UnitDefinition definition = gameModel.Definitions.GetUnit(definitionId);

        return new BattleUnit(
            new BattleUnitId(id),
            null,
            definitionId,
            side,
            definition.MaxHitpoints,
            Experience: 0,
            ExperienceGained: 0,
            definition.Level,
            Modifiers: [],
            StatusEffects: [],
            SummonerId: null,
            EquipmentAttackIds: [],
            Name: null,
            IsTypeLocked: false);
    }
}
