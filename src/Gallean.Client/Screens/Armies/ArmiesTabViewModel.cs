using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

internal enum ArmySortColumn
{
    Leader,
    Level,
    LeaderType,
    Movement,
    Leadership,
    Units,
    Items,
    Order,
    Experience
}

// The column the list is sorted by; Reversed = the header was clicked again.
internal readonly record struct ArmySortOrder(ArmySortColumn Column, bool Reversed);

// Gallean Upgrade (docs/armies-overview.md): the "Armies on the map" tab: one row per army of the player with its
// leader's portrait, the leader's numbers, the army's numbers and its order, a line of unit portraits under each row
// (Show units), sortable by every column. A row click closes the list and selects the army like its army bar card.
internal sealed partial class ArmiesTabViewModel : ManagementTabViewModel
{
    public ArmiesTabViewModel(GameModel gameModel, GameViewModel gameViewModel, ManagementScreenViewModel screen)
        : base(gameModel, gameViewModel)
    {
        Screen = screen;
        SortOrder = LastSortOrder;
        ShowUnits = LastShowUnits;

        RefreshView();

        RegisterSnapshotGatedCommands(SelectArmyCommand);
    }

    // Default: the army bar's order without the move-order split (leader type, then level and experience high first).
    public static readonly ArmySortOrder DefaultSortOrder = new(ArmySortColumn.LeaderType, Reversed: false);

    // The order and the Show units checkbox picked last (kept while the game runs; the checkbox is on at start).
    public static ArmySortOrder LastSortOrder { get; set; } = DefaultSortOrder;

    public const bool DefaultShowUnits = true;

    public static bool LastShowUnits { get; set; } = DefaultShowUnits;

    public override string TabHeader => Tr("Armies on the map");

    public override ResourceSetProjection ResourceProjection => ResourceSetProjection.All;

    public ManagementScreenViewModel Screen { get; }

    [ObservableProperty]
    public partial IReadOnlyList<ArmyRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowUnits { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LeaderArrow), nameof(LevelArrow), nameof(LeaderTypeArrow), nameof(MovementArrow), nameof(LeadershipArrow),
        nameof(UnitsArrow), nameof(ItemsArrow), nameof(OrderArrow), nameof(ExperienceArrow))]
    public partial ArmySortOrder SortOrder { get; private set; }

    public string LeaderArrow => GetArrow(ArmySortColumn.Leader);
    public string LevelArrow => GetArrow(ArmySortColumn.Level);
    public string LeaderTypeArrow => GetArrow(ArmySortColumn.LeaderType);
    public string MovementArrow => GetArrow(ArmySortColumn.Movement);
    public string LeadershipArrow => GetArrow(ArmySortColumn.Leadership);
    public string UnitsArrow => GetArrow(ArmySortColumn.Units);
    public string ItemsArrow => GetArrow(ArmySortColumn.Items);
    public string OrderArrow => GetArrow(ArmySortColumn.Order);
    public string ExperienceArrow => GetArrow(ArmySortColumn.Experience);

    private string GetArrow(ArmySortColumn column)
    {
        return SortOrder.Column != column ? string.Empty : SortOrder.Reversed ? "↑" : "↓";
    }

    // Each column's own order (name A-Z; level, movement, leadership, units, items: high first; leader type: the army
    // bar's type order; order: move order, exploring, auto rod, none, sooner arrival first; experience: closest to the
    // next level first), reversed on the second click; ties like the army bar: leader type, level, experience, name.
    public static IReadOnlyList<ArmyRowViewModel> Sort(IEnumerable<ArmyRowViewModel> rows, ArmySortOrder order)
    {
        bool reversed = order.Reversed;

        IOrderedEnumerable<ArmyRowViewModel> sorted = order.Column switch
        {
            ArmySortColumn.Leader => reversed
                ? rows.OrderByDescending(row => row.LeaderName, StringComparer.CurrentCultureIgnoreCase)
                : rows.OrderBy(row => row.LeaderName, StringComparer.CurrentCultureIgnoreCase),
            ArmySortColumn.Level => By(rows, row => row.Level, !reversed),
            ArmySortColumn.LeaderType => By(rows, row => row.LeaderTypeOrder, reversed),
            ArmySortColumn.Movement => ThenBy(By(rows, row => row.MovementPoints, !reversed), row => row.MaxMovementPoints, !reversed),
            ArmySortColumn.Leadership => ThenBy(By(rows, row => row.OccupiedLeadership, !reversed), row => row.Leadership, !reversed),
            ArmySortColumn.Units => ThenBy(By(rows, row => row.AliveUnits, !reversed), row => row.Units, !reversed),
            ArmySortColumn.Items => By(rows, row => row.ItemValueTotal, !reversed),
            ArmySortColumn.Order => ThenBy(By(rows, row => (int)row.Order.Kind, reversed), row => row.Order.Turns ?? 0, reversed),
            ArmySortColumn.Experience => By(rows, row => row.ExperienceLeft, reversed)
        };

        return sorted
            .ThenBy(row => row.LeaderTypeOrder)
            .ThenByDescending(row => row.Level)
            .ThenByDescending(row => row.Experience)
            .ThenBy(row => row.LeaderName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.StackId.Value, StringComparer.Ordinal)
            .ToList();
    }

    private static IOrderedEnumerable<ArmyRowViewModel> By(IEnumerable<ArmyRowViewModel> rows, Func<ArmyRowViewModel, int> key, bool descending)
    {
        return descending ? rows.OrderByDescending(key) : rows.OrderBy(key);
    }

    private static IOrderedEnumerable<ArmyRowViewModel> ThenBy(IOrderedEnumerable<ArmyRowViewModel> rows, Func<ArmyRowViewModel, int> key, bool descending)
    {
        return descending ? rows.ThenByDescending(key) : rows.ThenBy(key);
    }

    protected override void OnSnapshotChanged(GameSnapshot current)
    {
        RefreshView();
    }

    partial void OnShowUnitsChanged(bool value)
    {
        LastShowUnits = value;
    }

    [RelayCommand]
    private void SortBy(ArmySortColumn column)
    {
        SortOrder = SortOrder.Column == column ? SortOrder with { Reversed = !SortOrder.Reversed } : new ArmySortOrder(column, Reversed: false);
        LastSortOrder = SortOrder;
        Rows = Sort(Rows, SortOrder);
    }

    // Decision 3: a row click closes the list, selects the army and centres the camera on it (the army bar card's click).
    [RelayCommand(CanExecute = nameof(CanUseRows))]
    private void SelectArmy(ArmyRowViewModel row)
    {
        if (Game.RootScreen is WorldScreenViewModel world && WorldState.Stacks.ContainsKey(row.StackId))
        {
            Screen.Close();
            world.SelectArmyFromList(row.StackId);
        }
    }

    private bool CanUseRows()
    {
        return !IsBusy;
    }

    private void RefreshView()
    {
        GameSnapshot snapshot = GameModel.Snapshot;
        WorldState state = snapshot.WorldState;
        List<ArmyRowViewModel> rows = [];

        if (state.TurnInfo.CurrentPlayerId == snapshot.ViewPlayerId)
        {
            ICommandResult<WorldCommandError, WorldEvent, WorldGetArmyListCommand.Result> result =
                GameModel.World.DryRunCommand(new WorldGetArmyListCommand(snapshot.ViewPlayerId));
            WorldScreenViewModel? world = Game.RootScreen as WorldScreenViewModel;

            if (!result.Failed)
            {
                foreach (WorldGetArmyListCommand.Army army in result.Data.Armies)
                {
                    if (state.Stacks.TryGetValue(army.StackId, out WorldStack? stack))
                    {
                        ArmyOrderStatus order = world?.GetArmyOrderStatus(stack.Id) ?? new ArmyOrderStatus(ArmyOrderKind.None, null);
                        rows.Add(BuildRow(stack, army, order));
                    }
                }
            }
        }

        Rows = Sort(rows, SortOrder);
        CountText = rows.Count == 1 ? Tr("1 army") : Tr("{0} armies", rows.Count);
    }

    private ArmyRowViewModel BuildRow(WorldStack stack, WorldGetArmyListCommand.Army army, ArmyOrderStatus order)
    {
        IGameDefinitionProvider definitions = GameModel.Definitions;
        (WorldUnit leader, GridPosition _, UnitDefinition leaderDefinition) = stack.GetLeader(definitions);
        StackStats stackStats = GameModel.Stats.GetWorldStackStats(stack);
        UnitExperience experience = GameModel.Stats.GetWorldUnitExperience(leader);
        List<ArmyUnitViewModel> units = [];

        // The leader has the big portrait left of the columns; the line shows the other units in the army grid's order.
        foreach ((WorldUnit unit, _) in stack.Units.GetUnits())
        {
            if (unit.Id != leader.Id)
            {
                units.Add(BuildUnit(unit));
            }
        }

        return new ArmyRowViewModel(
            stack.Id,
            BuildUnit(leader),
            UnitNameResolver.Resolve(leader, definitions, GameModel.Texts),
            leader.Level,
            leaderDefinition.LeaderCategory is { } category ? (int)category : int.MaxValue,
            FormatLeaderType(leaderDefinition.LeaderCategory),
            stack.MovementPoints,
            stackStats.MaxMovementPoints,
            army.OccupiedLeadership,
            army.Leadership,
            army.AliveUnits,
            army.Units,
            new ResourceSetViewModel(army.ItemValue, ResourceSetProjection.All),
            order,
            FormatOrder(order),
            experience.Current,
            experience.NextLevel,
            experience.IsMaxLevel,
            units);
    }

    private ArmyUnitViewModel BuildUnit(WorldUnit unit)
    {
        UnitDefinition definition = GameModel.Definitions.GetUnit(unit.DefinitionId);

        return new ArmyUnitViewModel(
            unit.Id,
            new AssetSpriteKey.UnitFace(unit.DefinitionId) { ModId = GameModel.ModId },
            UnitNameResolver.Resolve(unit, GameModel.Definitions, GameModel.Texts),
            unit.Level,
            unit.Hitpoints,
            GameModel.Stats.GetWorldUnitStats(unit).MaxHitpoints,
            unit.IsAlive,
            UnitHighLevelRankResolver.Resolve(definition, unit.Level));
    }

    internal static string FormatLeaderType(UnitLeaderCategory? category)
    {
        return category switch
        {
            UnitLeaderCategory.Fighter => Tr("Fighter"),
            UnitLeaderCategory.Explorer => Tr("Explorer"),
            UnitLeaderCategory.Mage => Tr("Mage"),
            UnitLeaderCategory.Rod => Tr("Rod planter"),
            UnitLeaderCategory.Thief => Tr("Thief"),
            UnitLeaderCategory.Courier => Tr("Courier"),
            null => string.Empty
        };
    }

    private static string FormatOrder(ArmyOrderStatus order)
    {
        return order switch
        {
            { Kind: ArmyOrderKind.MoveOrder, Turns: 1 } => Tr("Move order, 1 turn"),
            { Kind: ArmyOrderKind.MoveOrder, Turns: { } turns } => Tr("Move order, {0} turns", turns),
            { Kind: ArmyOrderKind.MoveOrder } => Tr("Move order"),
            { Kind: ArmyOrderKind.Exploring } => Tr("Exploring"),
            { Kind: ArmyOrderKind.AutoRod } => Tr("Auto rod"),
            _ => string.Empty
        };
    }
}
