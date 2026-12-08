using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade: the battle sandbox setup screen (docs/battle-ai-designer.md, phase 3).
public sealed partial class VisualTests
{
    [AvaloniaTest]
    [NonParallelizable]
    public async Task BattleSandboxTest()
    {
        using Sandbox sb = Sandbox.Create();
        string previous = BattleSandboxScreenViewModel.ArmiesDirectory;
        BattleSandboxScreenViewModel.ArmiesDirectory = sb.GetPath("Battles/armies");

        try
        {
            (GameViewModel game, GameView window, _) = InitializeMapEditor(sb);

            await game.ShowMainMenuCommand.ExecuteAsync(null);
            await CaptureAsync(window, "main-menu");

            await game.ShowBattleSandboxCommand.ExecuteAsync(null);
            BattleSandboxScreenViewModel screen = Assert.IsOfType<BattleSandboxScreenViewModel>(game.RootScreen);
            await CaptureAsync(window, "empty");

            await BattleSandboxTests.BuildArmiesAsync(game, screen);
            Assert.That(screen.Defender.HasSelectedUnit, Is.True, "the last unit added is selected");
            await CaptureAsync(window, "defender-selected");
            screen.Attacker.PresetName = "Empire raiders";
            screen.Attacker.SavePresetCommand.Execute(null);
            screen.SetPlaceCommand.Execute(screen.Places.Single(option => option.Value == BattleBenchPlace.City));
            screen.CityLevelUpCommand.Execute(null);
            screen.CityLevelUpCommand.Execute(null);
            await screen.Attacker.UnitGrid.Slots.First(slot => slot.Position == GridPosition.FrontCenter).SelectCommand.ExecuteAsync(null);
            await CaptureAsync(window, "city");

            // Phase 4: items and upgrades. The banner first (marked: no Banner Bearer yet), then the upgrade list.
            screen.Attacker.EquipmentSlots[0].ClickCommand.Execute(null);
            await CaptureAsync(window, "items");
            MapEditorListPickerViewModel items = Assert.IsOfType<MapEditorListPickerViewModel>(game.TopScreen);
            items.Options.Single(option => Equals(option.Value, new ItemDefinitionId("G000IG1003"))).PickCommand.Execute(null);
            screen.Attacker.EquipmentSlots[4].ClickCommand.Execute(null);
            Assert.IsOfType<MapEditorListPickerViewModel>(game.TopScreen).Options.Single(option => Equals(option.Value, new ItemDefinitionId("G000IG2001"))).PickCommand.Execute(null);
            screen.LevelUpCommand.Execute(null);
            screen.LevelUpCommand.Execute(null);
            await CaptureAsync(window, "item-problem");
            screen.Attacker.ChooseUpgradesCommand.Execute(null);
            BattleSandboxUpgradesViewModel upgrades = Assert.IsOfType<BattleSandboxUpgradesViewModel>(game.TopScreen);
            upgrades.Options.Single(option => option.ModifierId == new UnitModifierDefinitionId("g000um4003")).SelectCommand.Execute(null);
            await CaptureAsync(window, "upgrades");
            upgrades.Options.Single(option => option.ModifierId == new UnitModifierDefinitionId("g000um4001")).SelectCommand.Execute(null);
            upgrades.ConfirmCommand.Execute(null);
            await CaptureAsync(window, "equipped");

            // Phase 5: Run N with the results popup.
            screen.RunCount = 300;
            screen.AlternateSides = true;
            screen.NextSeed = () => 1;
            await screen.RunCommand.ExecuteAsync(null);
            await CaptureAsync(window, "results");
            BattleSandboxRunViewModel results = Assert.IsOfType<BattleSandboxRunViewModel>(game.TopScreen);

            results.CloseCommand.Execute(null);

            screen.SetPlaceCommand.Execute(screen.Places.Single(option => option.Value == BattleBenchPlace.Capital));
            screen.Defender.Owners.Single(owner => owner.Race == WorldRace.Elf).SelectCommand.Execute(null);
            screen.Attacker.AllowsAnything = true;
            screen.SelectedDifficulty = screen.Difficulties.Single(option => option.Value == WorldDifficulty.VeryHard);
            await CaptureAsync(window, "capital");

            screen.Defender.Owners.Single(owner => owner.Race == WorldRace.Neutral).SelectCommand.Execute(null);
            screen.AsGarrison = true;
            await CaptureAsync(window, "problem");

            SettingsScreenViewModel settings = new(game) { InterfaceLanguage = Language.Russian };
            await game.ShowBattleSandboxCommand.ExecuteAsync(null);
            screen = Assert.IsOfType<BattleSandboxScreenViewModel>(game.RootScreen);
            await BattleSandboxTests.BuildArmiesAsync(game, screen);
            screen.SetPlaceCommand.Execute(screen.Places.Single(option => option.Value == BattleBenchPlace.City));
            screen.Defender.SelectedPreset = "Empire raiders";
            await CaptureAsync(window, "ru");
            await screen.Attacker.UnitGrid.Slots.First(slot => slot.Position == GridPosition.FrontCenter).SelectCommand.ExecuteAsync(null);
            screen.LevelUpTenCommand.Execute(null);
            await CaptureAsync(window, "ru-attacker-selected");
            screen.NextSeed = () => 1;
            screen.RunCount = 200;
            await screen.RunCommand.ExecuteAsync(null);
            await CaptureAsync(window, "ru-results");
            Assert.IsOfType<BattleSandboxRunViewModel>(game.TopScreen).CloseCommand.Execute(null);
            settings.InterfaceLanguage = Language.English;
        }
        finally
        {
            BattleSandboxScreenViewModel.ArmiesDirectory = previous;
        }
    }

    // Moving and removing units with the real mouse path: the view must hand drags to the screen (it once lacked
    // DragDropBehavior, so drags did nothing in the game while the view model tests passed). Headless input runs
    // synchronously, so the test needs no frame waits.
    [AvaloniaTest]
    [NonParallelizable]
    public async Task BattleSandboxDragTest()
    {
        using Sandbox sb = Sandbox.Create();
        string previous = BattleSandboxScreenViewModel.ArmiesDirectory;
        BattleSandboxScreenViewModel.ArmiesDirectory = sb.GetPath("Battles/armies");

        try
        {
            (GameViewModel game, GameView window, _) = InitializeMapEditor(sb);
            await game.ShowMainMenuCommand.ExecuteAsync(null);
            await game.ShowBattleSandboxCommand.ExecuteAsync(null);
            BattleSandboxScreenViewModel screen = Assert.IsOfType<BattleSandboxScreenViewModel>(game.RootScreen);
            await BattleSandboxTests.BuildArmiesAsync(game, screen);
            window.UpdateLayout();
            BattleSandboxScreenView view = window.GetVisualDescendants().OfType<BattleSandboxScreenView>().Single();

            // Every headless pointer event renders a frame; the animated backdrop makes each one take seconds.
            foreach (MainMenuBackgroundView background in view.GetVisualDescendants().OfType<MainMenuBackgroundView>())
            {
                background.IsVisible = false;
            }

            Point Center(Control control) => Assert.NotNull(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window));
            Point SlotPoint(BattleSandboxSideViewModel side, GridPosition position)
            {
                window.UpdateLayout();
                UnitGridSlotViewModel slot = side.UnitGrid.Slots.First(item => item.Position == position);
                return Center(view.GetVisualDescendants().OfType<Control>().First(control => control.DataContext == slot && control.Bounds.Width > 30));
            }

            void Press(Point start)
            {
                window.MouseMove(start);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(start + new Point(10, 10));
            }

            void Release(Point start, Point end)
            {
                for (int step = 1; step <= 4; step++)
                {
                    window.MouseMove(start + ((end - start) * (step / 4.0)));
                }

                window.MouseUp(end, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }

            // Within the attacker's grid.
            Point from = SlotPoint(screen.Attacker, GridPosition.BackBottom);
            Press(from);
            Release(from, SlotPoint(screen.Attacker, GridPosition.BackTop));
            Assert.That(screen.Attacker.Group.Slots[GridPosition.BackTop.ToIndex()]?.TypeId, Is.EqualTo(new UnitDefinitionId("g000uu0001")));
            Assert.That(screen.Attacker.Group.Slots[GridPosition.BackBottom.ToIndex()], Is.Null);

            // Across to the defender's grid.
            from = SlotPoint(screen.Attacker, GridPosition.BackTop);
            Press(from);
            Release(from, SlotPoint(screen.Defender, GridPosition.FrontTop));
            Assert.That(screen.Defender.Group.Slots[GridPosition.FrontTop.ToIndex()]?.TypeId, Is.EqualTo(new UnitDefinitionId("g000uu0001")));
            Assert.That(screen.Attacker.Group.Slots[GridPosition.BackTop.ToIndex()], Is.Null);

            // Onto the Remove zone, which shows while the unit is held.
            from = SlotPoint(screen.Defender, GridPosition.FrontTop);
            Press(from);
            Assert.That(screen.RemoveDropZone.IsVisible, Is.True);
            window.UpdateLayout();
            Control zone = view.GetVisualDescendants().OfType<Control>().Last(control => control.DataContext == screen.RemoveDropZone && control.IsEffectivelyVisible && control.Bounds.Width > 30);
            Release(from, Center(zone));
            Assert.That(screen.Defender.Group.Slots[GridPosition.FrontTop.ToIndex()], Is.Null);
            Assert.That(screen.ToArmy(screen.Defender).Units, Has.Length.EqualTo(2));
            Assert.That(screen.RemoveDropZone.IsVisible, Is.False);
        }
        finally
        {
            BattleSandboxScreenViewModel.ArmiesDirectory = previous;
        }
    }

    // Phase 6: Watch. The battle a Run lost, on the real battle screen, played by both AIs; instant resolve
    // finishes it exactly like that run; Continue goes back to the results.
    [AvaloniaTest]
    [NonParallelizable]
    public async Task BattleSandboxWatchTest()
    {
        using Sandbox sb = Sandbox.Create();
        string previous = BattleSandboxScreenViewModel.ArmiesDirectory;
        BattleSandboxScreenViewModel.ArmiesDirectory = sb.GetPath("Battles/armies");

        try
        {
            (GameViewModel game, GameView window, _) = InitializeMapEditor(sb);
            await game.ShowMainMenuCommand.ExecuteAsync(null);
            await game.ShowBattleSandboxCommand.ExecuteAsync(null);
            BattleSandboxScreenViewModel screen = Assert.IsOfType<BattleSandboxScreenViewModel>(game.RootScreen);
            await BattleSandboxTests.BuildArmiesAsync(game, screen);
            screen.Defender.SelectedAi = screen.Defender.Ais.Single(option => option.Value == "ruthless");
            screen.RunCount = 200;
            screen.NextSeed = () => 1;
            await screen.RunCommand.ExecuteAsync(null);
            BattleSandboxRunViewModel results = Assert.IsOfType<BattleSandboxRunViewModel>(game.TopScreen);
            BattleBenchRun loss = results.Result!.Runs.First(item => item.Winner == BattleBenchWinner.B);
            BattleSide lossWinner = loss.ArmyAAttacks ? BattleSide.Defender : BattleSide.Attacker;

            await results.WatchLossCommand.ExecuteAsync(null);
            BattleScreenViewModel watch = Assert.IsOfType<BattleScreenViewModel>(game.TopScreen);
            Assert.That(watch.SandboxWatch, Is.EqualTo(new BattleSandboxWatch(AiBrainRegistry.ClassicId, "ruthless", 1)));
            await WaitUntilAsync(() => watch.TransitionState is null);
            await SkipFramesAsync(5);
            Assert.That(watch.IsPlayerTurn, Is.False, "both sides are played by their AI");
            Assert.That(watch.IsBattleOver, Is.False, "instant resolve is tested in the middle of the battle");
            Assert.That(watch.AutoResolveCommand.CanExecute(null), Is.True);
            await CaptureAsync(window, "watch");

            watch.AutoResolveCommand.Execute(null);
            await Assert.IsOfType<ConfirmPromptViewModel>(game.TopScreen).ConfirmCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => watch.IsBattleOver);
            BattleState final = watch.GameModel.ActiveBattle!.State;
            Assert.That(final.Outcome!.WinningSide, Is.EqualTo(lossWinner));
            Assert.That(final.RoundNumber, Is.EqualTo(loss.Rounds));
            await CaptureAsync(window, "watch-end");

            watch.ExitBattleCommand.Execute(null);
            await WaitUntilAsync(() => game.TopScreen is BattleSandboxRunViewModel);
            Assert.That(game.TopScreen, Is.SameAs(results), "back to the results after the battle");
        }
        finally
        {
            BattleSandboxScreenViewModel.ArmiesDirectory = previous;
        }
    }
}
