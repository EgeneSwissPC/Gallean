using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade, armies overview phase 1 (docs/armies-overview.md): the Armies pill and list on S107 with the real
// pack and 14 armies (every leader type of the race, levels 1-7, wounded and dead units, items, a move order, explorers
// and a rod planter), opened with the K key; the unit line on and off, a real row click, then the same in Russian.
public sealed partial class VisualTests
{
    [AvaloniaTest]
    public async Task ArmiesListTest()
    {
        using Sandbox sb = Sandbox.Create();

        ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastShowUnits = true;

        GameModel gameModel = LoadArmiesScenario();
        (GameViewModel gameViewModel, GameView window) = Initialize(sb, BaseWidth, BaseHeight);
        SettingsScreenViewModel? settings = null;

        try
        {
            WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
            gameViewModel.ShowScreen(world);
            await WaitForWorldAsync(window);

            for (int i = 0; i < 100 && !world.OpenArmiesCommand.CanExecute(null); i++)
            {
                await SkipFramesAsync(10);
            }

            // Orders are client-side states: give Copy01 a move order, Copy02 and Copy05 auto explore, Copy03 auto rod.
            WorldStackId ordered = new("Copy01");
            WorldPosition target = FindOrderTarget(gameModel, ordered);
            world.RestoreMoveOrders(
            [
                new GameSaveMoveOrder("Copy01", target.X, target.Y, AvoidBattles: false, AutoExplore: false, AutoRod: false),
                new GameSaveMoveOrder("Copy02", null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
                new GameSaveMoveOrder("Copy05", null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
                new GameSaveMoveOrder("Copy03", null, null, AvoidBattles: false, AutoExplore: false, AutoRod: true)
            ]);
            await SkipFramesAsync(10);
            await CaptureAsync(window, "0-world");

            ArmiesTabViewModel armies = await OpenArmiesWithKeyAsync(window, gameViewModel);
            await TestContext.Out.WriteLineAsync(string.Join(Environment.NewLine, armies.Rows.Select(row =>
                $"{row.StackId}: {row.LeaderName} | {row.LevelText} | {row.LeaderTypeText} | {row.MovementText} | {row.LeadershipText} | {row.UnitsText} | " +
                $"{row.ItemValue.Resources.Gold} gold | {row.OrderText} | {row.ExperienceText} | units: {string.Join(", ", row.UnitLine.Select(unit => $"{unit.Level}{(unit.IsWounded ? " wounded" : string.Empty)}{(unit.IsAlive ? string.Empty : " dead")}"))}")));

            Assert.That(armies.Rows, Has.Count.EqualTo(15));
            Assert.That(armies.ShowUnits, Is.True);
            Assert.That(armies.Rows.Select(row => row.Order.Kind), Is.SupersetOf(new[] { ArmyOrderKind.MoveOrder, ArmyOrderKind.Exploring, ArmyOrderKind.AutoRod }));
            Assert.That(armies.Rows.SelectMany(row => row.UnitLine).Any(unit => unit.IsWounded), Is.True);
            Assert.That(armies.Rows.SelectMany(row => row.UnitLine).Any(unit => !unit.IsAlive), Is.True);
            await CaptureAsync(window, "1-list");

            // Scrolled to the end, the last row is whole.
            ScrollViewer scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "RowsScroll");
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            await SkipFramesAsync(10);
            await CaptureAsync(window, "2-list-end");

            // Show units off: one short line per army.
            CheckBox showUnits = window.GetVisualDescendants().OfType<CheckBox>().Single();
            await ClickControlAsync(window, showUnits);
            Assert.That(armies.ShowUnits, Is.False);
            Assert.That(ArmiesTabViewModel.LastShowUnits, Is.False);
            scroll.Offset = default;
            await SkipFramesAsync(10);
            await CaptureAsync(window, "3-no-units");

            // Sort by a header click (Experience), then a real click on the third row selects that army.
            Button experienceHeader = FindHeader(window, "Experience");
            await ClickControlAsync(window, experienceHeader);
            Assert.That(armies.SortOrder, Is.EqualTo(new ArmySortOrder(ArmySortColumn.Experience, Reversed: false)));
            await CaptureAsync(window, "4-sorted-experience");

            Button[] rows = [.. scroll.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("row-button"))];
            ArmyRowViewModel third = (ArmyRowViewModel)rows[2].DataContext!;
            await ClickControlAsync(window, rows[2]);
            await SkipFramesAsync(20);
            WorldPosition thirdPosition = gameModel.Snapshot.WorldState.Stacks[third.StackId].Position;
            await TestContext.Out.WriteLineAsync($"clicked {third.StackId} ({third.LeaderName}) at {thirdPosition}; camera {world.CameraFocus}");
            Assert.That(gameViewModel.TopScreen, Is.SameAs(world), "The list closes.");
            Assert.That(world.StackItems.Single(item => item.IsSelected).StackId, Is.EqualTo(third.StackId));
            Assert.That(world.CameraFocus, Is.EqualTo(thirdPosition));
            await SkipFramesAsync(30);
            await CaptureAsync(window, "5-selected");

            // Russian: units on and off.
            settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
            await SkipFramesAsync(20);
            await CaptureAsync(window, "6-world-ru");

            ArmiesTabViewModel russian = await OpenArmiesWithKeyAsync(window, gameViewModel);
            Assert.That(russian.ShowUnits, Is.False, "Remembered from the last opening.");
            Assert.That(russian.SortOrder, Is.EqualTo(new ArmySortOrder(ArmySortColumn.Experience, Reversed: false)), "Remembered from the last opening.");
            await CaptureAsync(window, "7-no-units-ru");

            russian.ShowUnits = true;
            russian.SortByCommand.Execute(ArmySortColumn.LeaderType);
            await SkipFramesAsync(10);
            await CaptureAsync(window, "8-list-ru");
        }
        finally
        {
            if (settings is not null)
            {
                settings.InterfaceLanguage = Language.English;
            }

            ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
            ArmiesTabViewModel.LastShowUnits = true;
        }
    }

    private static async Task<ArmiesTabViewModel> OpenArmiesWithKeyAsync(GameView window, GameViewModel gameViewModel)
    {
        window.KeyPress(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        window.KeyRelease(Key.K, RawInputModifiers.None, PhysicalKey.K, "k");
        await SkipFramesAsync(30);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);

        return Assert.IsOfType<ArmiesTabViewModel>(screen.SelectedTab);
    }

    private static async Task ClickControlAsync(GameView window, Control control)
    {
        Point point = Assert.NotNull(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window));
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await SkipFramesAsync(10);
    }

    private static Button FindHeader(Visual anywhere, string column)
    {
        ArmySortColumn wanted = Enum.Parse<ArmySortColumn>(column);

        return anywhere.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("column-sort") && button.CommandParameter is ArmySortColumn value && value == wanted);
    }

    // S107 after the game start, plus 14 copies of the hero on free explored tiles: each copy's leader becomes one of
    // the race's leaders (every type) at levels 1-7, with soldiers of the race up to its leadership (some wounded, some
    // dead), 0-4 potions and varied movement points left.
    private GameModel LoadArmiesScenario()
    {
        GameModel started = LoadScenario(null);
        started.World.DispatchCommandAsync(new WorldStartGameCommand()).GetAwaiter().GetResult();
        WorldState state = started.World.State;
        WorldPlayerId viewer = started.Snapshot.ViewPlayerId;
        IGameDefinitionProvider definitions = started.Definitions;
        WorldStack hero = state.Stacks.Values.First(stack => stack.OwnerId == viewer);
        WorldRaceDefinition race = definitions.GetRace(state.Players[viewer].Race);
        UnitDefinitionId[] leaders = [.. race.Leaders];
        UnitDefinitionId[] soldiers = [.. race.Units.Where(id => !definitions.GetUnit(id).IsLarge)];
        WorldPlan plan = WorldPlan.For(state);
        ItemDefinitionId potion = new("G000IG0005");
        ImmutableSortedDictionary<WorldStackId, WorldStack> stacks = state.Stacks;
        int copies = 0;

        IEnumerable<(int X, int Y)> offsets =
            from dy in Enumerable.Range(-8, 17)
            from dx in Enumerable.Range(-8, 17)
            where (dx != 0 || dy != 0) && dx % 2 == 0 && dy % 2 == 0
            orderby dx * dx + dy * dy, dy, dx
            select (dx, dy);

        foreach ((int X, int Y) offset in offsets)
        {
            WorldPosition position = new(hero.Position.X + offset.X, hero.Position.Y + offset.Y);

            if (copies >= 14 || !state.Map.IsValidPosition(position) ||
                state.Map.GetCellAt(position).Terrain == WorldMapTerrain.Water ||
                plan.GetStackAt(position) is not null || plan.GetFortificationAt(position) is not null)
            {
                continue;
            }

            UnitDefinition leaderDefinition = definitions.GetUnit(leaders[copies % leaders.Length]);
            int level = leaderDefinition.Level + copies % 7;
            WorldUnit leader = new(new WorldUnitId($"Copy{copies:D2}Leader"), leaderDefinition.Id, 1, 0, level, [], null, false);
            int maxHitpoints = started.Stats.GetWorldUnitStats(leader).MaxHitpoints;
            int nextLevel = started.Stats.GetWorldUnitExperience(leader).NextLevel;
            leader = leader with { Hitpoints = copies % 5 == 4 ? maxHitpoints / 3 : maxHitpoints, Experience = nextLevel * (copies * 13 % 10) / 10 };

            UnitGrid<WorldUnit>.Builder builder = new();
            builder.Place(leader, GridPosition.BackCenter, false);
            GridPosition[] free = [GridPosition.FrontCenter, GridPosition.FrontTop, GridPosition.FrontBottom, GridPosition.BackTop, GridPosition.BackBottom];
            int extra = Math.Min(free.Length, Math.Max(0, (leaderDefinition.Leadership ?? 1) - 1 - copies % 3));

            for (int i = 0; i < extra; i++)
            {
                UnitDefinitionId soldierId = soldiers[(copies + i) % soldiers.Length];
                WorldUnit soldier = new(new WorldUnitId($"Copy{copies:D2}Unit{i}"), soldierId, 1, 0, definitions.GetUnit(soldierId).Level, [], null, false);
                int soldierMax = started.Stats.GetWorldUnitStats(soldier).MaxHitpoints;
                int hitpoints = (copies + i) % 4 == 1 ? soldierMax / 2 : (copies + i) % 5 == 3 ? 0 : soldierMax;
                builder.Place(soldier with { Hitpoints = hitpoints }, free[i], false);
            }

            WorldStack copy = hero with
            {
                Id = new WorldStackId($"Copy{copies:D2}"),
                Position = position,
                Units = builder.Build(),
                Equipment = LeaderEquipment.Empty,
                Inventory = new WorldInventory([.. Enumerable.Range(0, copies % 5).Select(i => new WorldItem(new WorldItemId($"Copy{copies:D2}Item{i}"), potion, Charges: null))])
            };

            int maxMovement = started.Stats.GetWorldStackStats(copy).MaxMovementPoints;
            copy = copy with { MovementPoints = maxMovement * (copies % 4) / 3 > maxMovement ? maxMovement : maxMovement * (copies % 4) / 3 };
            stacks = stacks.Add(copy.Id, copy);
            copies++;
        }

        Assert.That(copies, Is.EqualTo(14), "not enough free explored tiles near the hero");

        return LoadScenario(state with { Stacks = stacks });
    }
}
