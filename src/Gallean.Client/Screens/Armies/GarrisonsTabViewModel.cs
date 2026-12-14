using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

internal enum GarrisonSortColumn
{
    City,
    Level,
    Units,
    Wounded,
    Slots
}

// The column the Garrisons tab is sorted by; Reversed = the header was clicked again.
internal readonly record struct GarrisonSortOrder(GarrisonSortColumn Column, bool Reversed);

// Gallean Upgrade (docs/armies-overview.md, phase 2): the "Garrisons" tab of the Armies screen: one row per city of
// the player (capital first), also those with an empty garrison, with the garrison's unit portraits and numbers,
// sortable by every column. A row click opens that city's screen like the Cities list (Esc returns here).
internal sealed partial class GarrisonsTabViewModel : ManagementTabViewModel
{
    public GarrisonsTabViewModel(GameModel gameModel, GameViewModel gameViewModel, ManagementScreenViewModel screen)
        : base(gameModel, gameViewModel)
    {
        Screen = screen;
        SortOrder = LastSortOrder;

        RefreshView();

        RegisterSnapshotGatedCommands(EnterCityCommand);
    }

    // Default: by name, like the Cities list.
    public static readonly GarrisonSortOrder DefaultSortOrder = new(GarrisonSortColumn.City, Reversed: false);

    // The order picked last (kept while the game runs).
    public static GarrisonSortOrder LastSortOrder { get; set; } = DefaultSortOrder;

    public override string TabHeader => Tr("Garrisons");

    public override ResourceSetProjection ResourceProjection => ResourceSetProjection.All;

    public ManagementScreenViewModel Screen { get; }

    [ObservableProperty]
    public partial IReadOnlyList<GarrisonRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CityArrow), nameof(LevelArrow), nameof(UnitsArrow), nameof(WoundedArrow), nameof(SlotsArrow))]
    public partial GarrisonSortOrder SortOrder { get; private set; }

    public string CityArrow => GetArrow(GarrisonSortColumn.City);
    public string LevelArrow => GetArrow(GarrisonSortColumn.Level);
    public string UnitsArrow => GetArrow(GarrisonSortColumn.Units);
    public string WoundedArrow => GetArrow(GarrisonSortColumn.Wounded);
    public string SlotsArrow => GetArrow(GarrisonSortColumn.Slots);

    private string GetArrow(GarrisonSortColumn column)
    {
        return SortOrder.Column != column ? string.Empty : SortOrder.Reversed ? "↑" : "↓";
    }

    // Capital first in every order; then each column's own order (name A-Z; level, units alive, wounded, slots used:
    // high first, units ties by total, slots ties by capacity), reversed on the second click; ties by name.
    public static IReadOnlyList<GarrisonRowViewModel> Sort(IEnumerable<GarrisonRowViewModel> rows, GarrisonSortOrder order)
    {
        bool reversed = order.Reversed;
        IOrderedEnumerable<GarrisonRowViewModel> sorted = rows.OrderByDescending(row => row.IsCapital);

        sorted = order.Column switch
        {
            GarrisonSortColumn.City => reversed
                ? sorted.ThenByDescending(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                : sorted.ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase),
            GarrisonSortColumn.Level => ThenBy(sorted, row => row.Level, !reversed),
            GarrisonSortColumn.Units => ThenBy(ThenBy(sorted, row => row.AliveUnits, !reversed), row => row.UnitCount, !reversed),
            GarrisonSortColumn.Wounded => ThenBy(sorted, row => row.WoundedUnits, !reversed),
            GarrisonSortColumn.Slots => ThenBy(ThenBy(sorted, row => row.OccupiedSlots, !reversed), row => row.TotalSlots, !reversed)
        };

        return sorted
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Id.Value, StringComparer.Ordinal)
            .ToList();
    }

    private static IOrderedEnumerable<GarrisonRowViewModel> ThenBy(IOrderedEnumerable<GarrisonRowViewModel> rows, Func<GarrisonRowViewModel, int> key, bool descending)
    {
        return descending ? rows.ThenByDescending(key) : rows.ThenBy(key);
    }

    protected override void OnSnapshotChanged(GameSnapshot current)
    {
        RefreshView();
    }

    [RelayCommand]
    private void SortBy(GarrisonSortColumn column)
    {
        SortOrder = SortOrder.Column == column ? SortOrder with { Reversed = !SortOrder.Reversed } : new GarrisonSortOrder(column, Reversed: false);
        LastSortOrder = SortOrder;
        Rows = Sort(Rows, SortOrder);
    }

    // A row click opens the city's screen on top of the list, like the Cities list; closing it returns here.
    [RelayCommand(CanExecute = nameof(CanUseRows))]
    private void EnterCity(GarrisonRowViewModel row)
    {
        if (WorldState.Fortifications.ContainsKey(row.Id))
        {
            Game.OpenScreen(ManagementScreenViewModel.CreateForFortification(GameModel, Game, row.Id));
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
        List<GarrisonRowViewModel> rows = [];

        if (state.TurnInfo.CurrentPlayerId == snapshot.ViewPlayerId)
        {
            ICommandResult<WorldCommandError, WorldEvent, WorldGetCitiesOverviewCommand.Result> result =
                GameModel.World.DryRunCommand(new WorldGetCitiesOverviewCommand());

            if (!result.Failed)
            {
                foreach (WorldGetCitiesOverviewCommand.City info in result.Data.Cities)
                {
                    if (state.Fortifications.GetValueOrDefault(info.FortificationId) is { } fortification)
                    {
                        rows.Add(BuildRow(fortification, info));
                    }
                }
            }
        }

        Rows = Sort(rows, SortOrder);
        CountText = rows.Count == 1 ? Tr("1 garrison") : Tr("{0} garrisons", rows.Count);
    }

    private GarrisonRowViewModel BuildRow(WorldFortification fortification, WorldGetCitiesOverviewCommand.City info)
    {
        List<ArmyUnitViewModel> units = [];

        foreach ((WorldUnit unit, _) in fortification.Garrison.GetUnits())
        {
            units.Add(BuildUnit(unit));
        }

        return new GarrisonRowViewModel(
            fortification.Id,
            GameModel.Texts.GetScenarioText(fortification.NameTextId),
            fortification is WorldCapital,
            fortification is WorldCity city ? city.DefinitionId.Level : 0,
            units,
            units.Count - info.DeadUnits,
            info.WoundedUnits,
            info.OccupiedCapacity,
            info.TotalCapacity);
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
}
