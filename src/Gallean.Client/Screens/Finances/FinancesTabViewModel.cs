using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

internal enum FinanceSortColumn
{
    Resource,
    Level,
    Status,
    Income,
    Owner
}

// The column the list is sorted by; Reversed = the header was clicked again.
internal readonly record struct FinanceSortOrder(FinanceSortColumn Column, bool Reversed);

// Gallean Upgrade (docs/finances-overview.md): the player's gold mines and mana sources on one screen, with level,
// upgrade status and income, sortable by every column; "Show all visible mines" adds other mines on explored tiles.
internal sealed partial class FinancesTabViewModel : ManagementTabViewModel
{
    // Status column order: running upgrades first, then paused ones, idle, fully upgraded, and other players' mines.
    private const int UpgradingOrder = 0;
    private const int PausedOrder = 1;
    private const int IdleOrder = 2;
    private const int MaxLevelOrder = 3;
    private const int HiddenOrder = 4;

    public FinancesTabViewModel(GameModel gameModel, GameViewModel gameViewModel, ManagementScreenViewModel screen)
        : base(gameModel, gameViewModel)
    {
        Screen = screen;
        SortOrder = LastSortOrder;
        ShowAllVisible = LastShowAllVisible;

        RefreshView();
    }

    public static readonly FinanceSortOrder DefaultSortOrder = new(FinanceSortColumn.Resource, Reversed: false);

    // The order and the checkbox picked last (kept while the game runs).
    public static FinanceSortOrder LastSortOrder { get; set; } = DefaultSortOrder;

    public static bool LastShowAllVisible { get; set; }

    public override string TabHeader => Tr("Finances");

    public override ResourceSetProjection ResourceProjection => ResourceSetProjection.All;

    public ManagementScreenViewModel Screen { get; }

    [ObservableProperty]
    public partial IReadOnlyList<FinanceRowViewModel> Rows { get; private set; } = [];

    // Large maps: mines have levels and upgrades (the level and status columns).
    [ObservableProperty]
    public partial bool HasLevels { get; private set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial ResourceSetViewModel Totals { get; private set; } = new(WorldResourceSet.Empty, ResourceSetProjection.All);

    [ObservableProperty]
    public partial bool ShowAllVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResourceArrow), nameof(LevelArrow), nameof(StatusArrow), nameof(IncomeArrow), nameof(OwnerArrow))]
    public partial FinanceSortOrder SortOrder { get; private set; }

    public string ResourceArrow => GetArrow(FinanceSortColumn.Resource);
    public string LevelArrow => GetArrow(FinanceSortColumn.Level);
    public string StatusArrow => GetArrow(FinanceSortColumn.Status);
    public string IncomeArrow => GetArrow(FinanceSortColumn.Income);
    public string OwnerArrow => GetArrow(FinanceSortColumn.Owner);

    private string GetArrow(FinanceSortColumn column)
    {
        return SortOrder.Column != column ? string.Empty : SortOrder.Reversed ? "↑" : "↓";
    }

    // Each column's own order (resource: gold first; level, income: high first; status: upgrading first; owner: you
    // first, unowned last), reversed on the second click; ties by resource type, then income high first.
    public static IReadOnlyList<FinanceRowViewModel> Sort(IEnumerable<FinanceRowViewModel> rows, FinanceSortOrder order)
    {
        bool reversed = order.Reversed;

        IOrderedEnumerable<FinanceRowViewModel> sorted = order.Column switch
        {
            FinanceSortColumn.Resource => By(rows, row => (int)row.ResourceType, reversed),
            FinanceSortColumn.Level => By(rows, row => row.Level, !reversed),
            FinanceSortColumn.Status => By(rows, row => row.StatusOrder, reversed),
            FinanceSortColumn.Income => By(rows, row => row.Income, !reversed),
            FinanceSortColumn.Owner => ThenBy(By(rows, row => row.OwnerOrder, reversed), row => row.OwnerText, reversed)
        };

        return sorted
            .ThenBy(row => (int)row.ResourceType)
            .ThenByDescending(row => row.Income)
            .ThenBy(row => row.Id.Value, StringComparer.Ordinal)
            .ToList();
    }

    private static IOrderedEnumerable<FinanceRowViewModel> By(IEnumerable<FinanceRowViewModel> rows, Func<FinanceRowViewModel, int> key, bool descending)
    {
        return descending ? rows.OrderByDescending(key) : rows.OrderBy(key);
    }

    private static IOrderedEnumerable<FinanceRowViewModel> ThenBy(IOrderedEnumerable<FinanceRowViewModel> rows, Func<FinanceRowViewModel, string> key, bool descending)
    {
        return descending
            ? rows.ThenByDescending(key, StringComparer.CurrentCultureIgnoreCase)
            : rows.ThenBy(key, StringComparer.CurrentCultureIgnoreCase);
    }

    protected override void OnSnapshotChanged(GameSnapshot current)
    {
        RefreshView();
    }

    partial void OnShowAllVisibleChanged(bool value)
    {
        LastShowAllVisible = value;
        RefreshView();
    }

    [RelayCommand]
    private void SortBy(FinanceSortColumn column)
    {
        SortOrder = SortOrder.Column == column ? SortOrder with { Reversed = !SortOrder.Reversed } : new FinanceSortOrder(column, Reversed: false);
        LastSortOrder = SortOrder;
        Rows = Sort(Rows, SortOrder);
    }

    private void RefreshView()
    {
        GameSnapshot snapshot = GameModel.Snapshot;
        ICommandResult<WorldCommandError, WorldEvent, WorldGetFinancesOverviewCommand.Result> result =
            GameModel.World.DryRunCommand(new WorldGetFinancesOverviewCommand { IncludeVisible = ShowAllVisible });
        List<FinanceRowViewModel> rows = [];
        WorldResourceSet totals = WorldResourceSet.Empty;

        if (!result.Failed && snapshot.WorldState.TurnInfo.CurrentPlayerId == snapshot.ViewPlayerId)
        {
            foreach (WorldGetFinancesOverviewCommand.Mine mine in result.Data.Mines)
            {
                rows.Add(BuildRow(mine, snapshot.WorldState));
            }

            totals = result.Data.Totals;
            HasLevels = result.Data.HasLevels;
        }

        Rows = Sort(rows, SortOrder);
        Totals = new ResourceSetViewModel(totals, ResourceSetProjection.All);

        int own = rows.Count(row => row.IsOwn);
        CountText = own == 1 ? Tr("1 mine") : Tr("{0} mines", own);
    }

    private FinanceRowViewModel BuildRow(WorldGetFinancesOverviewCommand.Mine mine, WorldState state)
    {
        (string status, int statusOrder, bool warning) = FormatStatus(mine);
        (string owner, int ownerOrder) = FormatOwner(mine, state);

        return new FinanceRowViewModel(
            mine.NodeId,
            mine.ResourceType,
            WorldTileInfoViewModel.FormatResourceNodeTitle(mine.ResourceType),
            GetIcon(mine.ResourceType),
            mine.Level,
            $"{mine.Level} / {mine.MaxLevel}",
            status,
            statusOrder,
            warning,
            mine.Income,
            owner,
            ownerOrder,
            mine.IsOwn,
            mine.Position);
    }

    private static (string Text, int Order, bool IsWarning) FormatStatus(WorldGetFinancesOverviewCommand.Mine mine)
    {
        if (!mine.IsOwn)
        {
            return (string.Empty, HiddenOrder, false);
        }
        else if (mine.Upgrade is { Paused: true } paused)
        {
            return (Tr("Paused (captured), resume {0} gold", mine.ResumeCost ?? 0), PausedOrder, true);
        }
        else if (mine.Upgrade is { } upgrade)
        {
            return (Tr("Upgrading to {0}: {1} / {2} turns", upgrade.TargetLevel, upgrade.TurnsDone, upgrade.TotalTurns), UpgradingOrder, false);
        }
        else if (mine.Level >= mine.MaxLevel)
        {
            return (Tr("Max level"), MaxLevelOrder, false);
        }
        else
        {
            return (Tr("Idle"), IdleOrder, false);
        }
    }

    private (string Text, int Order) FormatOwner(WorldGetFinancesOverviewCommand.Mine mine, WorldState state)
    {
        if (mine.IsOwn)
        {
            return (Tr("You"), 0);
        }
        else if (mine.OwnerId is { } ownerId && state.Players.GetValueOrDefault(ownerId) is { } player)
        {
            string name = GameModel.Texts.GetScenarioText(player.NameTextId);

            if (string.IsNullOrWhiteSpace(name))
            {
                name = GameModel.Texts.GetGlobalText(GameModel.Definitions.GetRace(player.Race).NameTextId).Text;
            }

            return (name, 1);
        }
        else
        {
            return (Tr("Unowned"), 2);
        }
    }

    private static IconMoniker GetIcon(WorldResourceType type)
    {
        return type switch
        {
            WorldResourceType.Gold => IconMoniker.Gold,
            WorldResourceType.LifeMana => IconMoniker.ManaLife,
            WorldResourceType.DeathMana => IconMoniker.ManaDeath,
            WorldResourceType.RuneMana => IconMoniker.ManaRune,
            WorldResourceType.InfernalMana => IconMoniker.ManaInfernal,
            WorldResourceType.GroveMana => IconMoniker.ManaGrove
        };
    }
}
